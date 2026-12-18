using System.Security.Cryptography;
using YesOrYesVault.Core.Abstractions;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Infrastructure.Firebase;
using YesOrYesVault.Infrastructure.Firestore;

namespace YesOrYesVault.Infrastructure.Account;

/// <summary>
/// Flujos de cuenta: registro, verificación de correo, inicio de sesión y alta de equipo
/// con código de recuperación. El usuario es independiente de cualquier organización:
/// las organizaciones se crean o se unen después (ver OrganizationService).
/// El cambio de contraseña maestra está en AccountService.PasswordChange.cs.
/// </summary>
public sealed partial class AccountService
{
    public const int MinPasswordLength = 12;

    private readonly FirebaseAuthClient _auth;
    private readonly FirestoreClient _db;
    private readonly IHardwareKeyProvider _hello;
    private readonly LocalDeviceStore _devices;

    public AccountService(FirebaseAuthClient auth, FirestoreClient db, IHardwareKeyProvider hello, LocalDeviceStore devices)
    {
        _auth = auth;
        _db = db;
        _hello = hello;
        _devices = devices;
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Registro
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Paso 1: crea la cuenta en Firebase (con el AuthKey) y manda el correo de verificación.
    /// Si el correo ya tiene una cuenta a medio registrar y la contraseña es la misma, se retoma
    /// (sin la contraseña nadie puede continuar el registro de otro: Firebase no lo deja entrar).
    /// </summary>
    public async Task<AccountContext> StartRegistrationAsync(string email, string password, CancellationToken ct = default)
    {
        email = email.Trim();
        if (password.Length < MinPasswordLength)
            throw new AccountException($"La contraseña maestra debe tener al menos {MinPasswordLength} caracteres.");

        var master = await MasterKeyDerivation.DeriveAsync(password, email, ct: ct);
        try
        {
            try
            {
                await _auth.SignUpAsync(email, master.AuthKey, ct);
            }
            catch (FirebaseAuthException e) when (e.Code == "EMAIL_EXISTS")
            {
                await ResumeExistingRegistrationAsync(email, master, ct);
                return new AccountContext(email, master);
            }

            await _auth.SendEmailVerificationAsync(ct);
            return new AccountContext(email, master);
        }
        catch
        {
            master.Dispose();
            throw;
        }
    }

    public Task ResendVerificationAsync(CancellationToken ct = default) => _auth.SendEmailVerificationAsync(ct);

    public Task<bool> IsEmailVerifiedAsync(CancellationToken ct = default) => _auth.IsEmailVerifiedAsync(ct);

    /// <summary>
    /// Paso 2 (con el correo ya verificado): perfil, llaves, registro de este equipo con
    /// Windows Hello, copia de recuperación y bóveda personal. Devuelve el código de
    /// recuperación, que se muestra una sola vez.
    /// </summary>
    /// <param name="progress">Avisa cada paso (correo verificado, huella 1, huella 2, terminando) para la pantalla.</param>
    public async Task<(VaultSession Session, string RecoveryCode)> CompleteRegistrationAsync(
        AccountContext context, string nombreCompleto, IProgress<RegistrationStage>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nombreCompleto))
            throw new AccountException("Escribe tu nombre.");
        if (!await _auth.IsEmailVerifiedAsync(ct))
            throw new AccountException("Todavía no se verifica el correo. Hay que abrir el enlace que se envió.");
        if (!await _hello.IsAvailableAsync())
            throw new AccountException("Configura Windows Hello (huella o PIN) en Configuración → Cuentas → Opciones de inicio de sesión.");

        progress?.Report(RegistrationStage.EmailVerified);

        var fb = _auth.RequireSession();
        string uid = fb.Uid;
        string nombre = nombreCompleto.Trim();

        if (await IsRegistrationCompleteAsync(uid, ct))
            throw new AccountException("Esta cuenta ya está registrada. Inicia sesión normalmente.");

        // Nada se guarda hasta tener las dos huellas: si se cancela una, se puede reintentar desde aquí.
        // Perfil, equipo y copia de recuperación van juntos en un solo commit atómico.
        var keys = UserKeyPair.Generate();
        try
        {
            var device = await PrepareDeviceAsync(context, uid, keys, progress, ct);
            progress?.Report(RegistrationStage.Finishing);

            string recoveryCode = RecoveryCode.Generate();
            byte[] codeBytes = RecoveryCode.Parse(recoveryCode);
            EncryptedPayload recoveryBlob;
            try
            {
                recoveryBlob = PrivateKeyProtector.Protect(
                    keys, context.Master.EncryptionKey, codeBytes, PrivateKeyProtector.RecoveryContext(uid));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(codeBytes);
            }

            await _db.CommitAsync(
            [
                // Set sin precondición: también repara perfiles de registros que quedaron a medias
                // (las reglas solo lo permiten mientras no exista la copia de recuperación)
                new FirestoreWrite.Set(FirestorePaths.Usuario(uid), new Dictionary<string, object?>
                {
                    ["email"] = fb.Email,
                    ["nombre_completo"] = nombre,
                    ["public_key"] = keys.ExportPublicKeyPem(),
                    ["fecha_registro"] = DateTimeOffset.UtcNow
                }),
                new FirestoreWrite.Set(device.DocumentPath, device.Fields) { MustExist = false },
                new FirestoreWrite.Set(FirestorePaths.Recuperacion(uid), new Dictionary<string, object?>
                {
                    ["llave_privada"] = EncryptedPayloadMapper.ToMap(recoveryBlob),
                    ["fecha_creacion"] = DateTimeOffset.UtcNow
                })
            ], ct);

            _devices.Save(uid, device.Local);

            var session = new VaultSession(uid, fb.Email, nombre, keys);
            await EnsurePersonalVaultAsync(session, ct);

            context.Dispose();
            return (session, recoveryCode);
        }
        catch
        {
            keys.Dispose();
            throw;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Inicio de sesión
    // ═════════════════════════════════════════════════════════════════════════

    /// <param name="progress">
    /// Avisa cuando la contraseña fue aceptada (antes de pedir la huella) y cuando la huella abrió la llave,
    /// para que la pantalla lo muestre en cada paso.
    /// </param>
    public async Task<LoginResult> LoginAsync(
        string email, string password, IProgress<LoginStage>? progress = null, CancellationToken ct = default)
    {
        email = email.Trim();
        var master = await MasterKeyDerivation.DeriveAsync(password, email, ct: ct);
        var context = new AccountContext(email, master);
        try
        {
            await _auth.SignInAsync(email, master.AuthKey, ct);
            progress?.Report(LoginStage.PasswordAccepted); // Firebase aceptó la AuthKey: la contraseña es correcta

            if (!await _auth.IsEmailVerifiedAsync(ct))
                return new LoginResult(LoginStatus.EmailNotVerified, Context: context);

            var fb = _auth.RequireSession();
            var user = await _db.GetAsync(FirestorePaths.Usuario(fb.Uid), ct);
            if (user is null)
                return new LoginResult(LoginStatus.RegistrationIncomplete, Context: context);

            // ¿Este equipo está registrado y sigue vigente?
            var local = _devices.Get(fb.Uid);
            var device = local is null
                ? null
                : await _db.GetAsync(FirestorePaths.Dispositivo(fb.Uid, local.DeviceId), ct);

            if (local is null || device is null || !await _hello.HasKeyAsync(local.KeyName))
            {
                _devices.Remove(fb.Uid);

                // Perfil sin copia de recuperación: un registro que quedó a medias → se retoma
                if (await _db.GetAsync(FirestorePaths.Recuperacion(fb.Uid), ct) is null)
                    return new LoginResult(LoginStatus.RegistrationIncomplete, Context: context);

                return new LoginResult(LoginStatus.DeviceNotRegistered, Context: context);
            }

            // Huella → secreto_chip → KEK → llave privada
            byte[] challenge = Convert.FromBase64String(device.GetString("reto")
                ?? throw new AccountException("El registro de este equipo está dañado. Usa el código de recuperación."));
            byte[] secret = await _hello.DeriveSecretAsync(local.KeyName, challenge, ct);

            UserKeyPair keys;
            bool usedPending;
            try
            {
                keys = UnprotectCurrentOrPending(
                    device, master.EncryptionKey, secret,
                    PrivateKeyProtector.DeviceContext(fb.Uid, local.DeviceId), out usedPending);
            }
            catch (CryptographicException)
            {
                throw new AccountException("No se pudo abrir la llave en este equipo. Usa el código de recuperación.");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(secret);
            }

            progress?.Report(LoginStage.FingerprintAccepted); // la huella abrió la llave privada

            try
            {
                // Abrió la copia pendiente: un cambio de contraseña quedó a medias (paso 3) y se termina aquí
                if (usedPending) await FinishPendingPasswordChangeAsync(fb.Uid, ct);

                return await FinishUnlockAsync(context, user, keys, ct);
            }
            catch
            {
                keys.Dispose();
                throw;
            }
        }
        catch
        {
            context.Dispose();
            _auth.SignOut();
            throw;
        }
    }

    /// <summary>
    /// Inicio de sesión con contraseña + código de recuperación (sin huella): abre la llave
    /// con el código y vuelve a registrar este equipo con Windows Hello.
    /// </summary>
    /// <param name="progress">Avisa contraseña aceptada, código aceptado y cada una de las dos huellas.</param>
    public async Task<LoginResult> LoginWithRecoveryCodeAsync(
        string email, string password, string recoveryCode, IProgress<RecoveryStage>? progress = null,
        CancellationToken ct = default)
    {
        email = email.Trim();
        var master = await MasterKeyDerivation.DeriveAsync(password, email, ct: ct);
        var context = new AccountContext(email, master);
        try
        {
            await _auth.SignInAsync(email, master.AuthKey, ct);
            progress?.Report(RecoveryStage.PasswordAccepted);

            if (!await _auth.IsEmailVerifiedAsync(ct))
                return new LoginResult(LoginStatus.EmailNotVerified, Context: context);

            var fb = _auth.RequireSession();
            if (await _db.GetAsync(FirestorePaths.Usuario(fb.Uid), ct) is null
                || await _db.GetAsync(FirestorePaths.Recuperacion(fb.Uid), ct) is null)
                return new LoginResult(LoginStatus.RegistrationIncomplete, Context: context);

            return await RecoverOnThisDeviceAsync(context, recoveryCode, progress, ct);
        }
        catch
        {
            context.Dispose();
            _auth.SignOut();
            throw;
        }
    }

    /// <summary>Equipo nuevo o revocado: abre la llave con el código de recuperación y registra este equipo.</summary>
    public async Task<LoginResult> RecoverOnThisDeviceAsync(
        AccountContext context, string recoveryCode, IProgress<RecoveryStage>? progress = null,
        CancellationToken ct = default)
    {
        var fb = _auth.RequireSession();
        var user = await _db.GetAsync(FirestorePaths.Usuario(fb.Uid), ct)
                   ?? throw new AccountException("La cuenta no tiene perfil. Hay que completar el registro.");
        var recovery = await _db.GetAsync(FirestorePaths.Recuperacion(fb.Uid), ct)
                       ?? throw new AccountException("La cuenta no tiene copia de recuperación.");

        byte[] codeBytes;
        try
        {
            codeBytes = RecoveryCode.Parse(recoveryCode);
        }
        catch (FormatException e)
        {
            throw new AccountException(e.Message);
        }

        UserKeyPair keys;
        bool usedPending;
        try
        {
            keys = UnprotectCurrentOrPending(
                recovery, context.Master.EncryptionKey, codeBytes,
                PrivateKeyProtector.RecoveryContext(fb.Uid), out usedPending);
        }
        catch (CryptographicException)
        {
            throw new AccountException("El código de recuperación es incorrecto.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(codeBytes);
        }

        progress?.Report(RecoveryStage.CodeAccepted);

        try
        {
            if (!await _hello.IsAvailableAsync())
                throw new AccountException("Configura Windows Hello en este equipo para poder registrarlo.");

            // Abrió la copia pendiente: se termina el cambio de contraseña que quedó a medias
            if (usedPending) await FinishPendingPasswordChangeAsync(fb.Uid, ct);

            // Las dos huellas del registro del equipo se avisan como pasos de la recuperación
            var deviceProgress = progress is null ? null : new InlineProgress<RegistrationStage>(stage =>
            {
                if (stage == RegistrationStage.FirstFingerprint) progress.Report(RecoveryStage.FirstFingerprint);
                else if (stage == RegistrationStage.SecondFingerprint) progress.Report(RecoveryStage.SecondFingerprint);
            });

            await RegisterThisDeviceAsync(context, fb.Uid, keys, deviceProgress, ct);
            progress?.Report(RecoveryStage.DeviceRegistered);
            return await FinishUnlockAsync(context, user, keys, ct);
        }
        catch
        {
            keys.Dispose();
            throw;
        }
    }

    /// <summary>Cancela un flujo a medias (pantalla de verificación o de recuperación).</summary>
    public void Cancel(AccountContext context)
    {
        context.Dispose();
        _auth.SignOut();
    }

    public void SignOut(VaultSession? session)
    {
        session?.Dispose();
        _auth.SignOut();
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Internos
    // ═════════════════════════════════════════════════════════════════════════

    private async Task<LoginResult> FinishUnlockAsync(
        AccountContext context, FirestoreDocument user, UserKeyPair keys, CancellationToken ct)
    {
        var fb = _auth.RequireSession();

        // Defensa extra: la llave abierta debe corresponder a la pública publicada en el perfil
        if (user.GetString("public_key") != keys.ExportPublicKeyPem())
            throw new AccountException("La llave no coincide con la registrada en el perfil.");

        var session = new VaultSession(fb.Uid, fb.Email, user.GetString("nombre_completo") ?? fb.Email, keys);
        context.Dispose();

        await EnsurePersonalVaultAsync(session, ct);
        return new LoginResult(LoginStatus.Unlocked, Session: session);
    }

    /// <summary>Lo necesario para guardar el registro de un equipo (aún sin escribir en Firestore).</summary>
    private sealed record PreparedDevice(string DocumentPath, Dictionary<string, object?> Fields, LocalDevice Local);

    /// <summary>
    /// Crea la llave de Windows Hello (huella 1), firma un reto nuevo (huella 2) y cifra la llave
    /// privada para este equipo. No escribe nada: quien llama lo guarda (solo o en un commit).
    /// </summary>
    private async Task<PreparedDevice> PrepareDeviceAsync(
        AccountContext context, string uid, UserKeyPair keys, IProgress<RegistrationStage>? progress, CancellationToken ct)
    {
        string deviceId = Guid.NewGuid().ToString("N");
        string keyName = $"YesOrYesVault_{uid}";

        progress?.Report(RegistrationStage.FirstFingerprint);
        await _hello.CreateKeyAsync(keyName, ct);                                // huella #1: crear la llave en el TPM
        byte[] challenge = RandomNumberGenerator.GetBytes(32);
        progress?.Report(RegistrationStage.SecondFingerprint);
        byte[] secret = await _hello.DeriveSecretAsync(keyName, challenge, ct);   // huella #2: firmar el reto
        try
        {
            var blob = PrivateKeyProtector.Protect(
                keys, context.Master.EncryptionKey, secret, PrivateKeyProtector.DeviceContext(uid, deviceId));

            return new PreparedDevice(
                FirestorePaths.Dispositivo(uid, deviceId),
                new Dictionary<string, object?>
                {
                    ["nombre"] = Environment.MachineName,
                    ["reto"] = Convert.ToBase64String(challenge),
                    ["llave_privada"] = EncryptedPayloadMapper.ToMap(blob),
                    ["fecha_registro"] = DateTimeOffset.UtcNow
                },
                new LocalDevice(deviceId, keyName));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    /// <summary>Registra este equipo en una cuenta que ya existe (recuperación o equipo nuevo).</summary>
    private async Task RegisterThisDeviceAsync(
        AccountContext context, string uid, UserKeyPair keys, IProgress<RegistrationStage>? progress, CancellationToken ct)
    {
        // Si este equipo ya tenía un registro anterior, se elimina: su llave de Windows Hello
        // se va a reemplazar y esa copia cifrada quedaría inservible.
        var previous = _devices.Get(uid);
        if (previous is not null)
        {
            try
            {
                await _db.DeleteAsync(FirestorePaths.Dispositivo(uid, previous.DeviceId), ct);
            }
            catch (FirestoreException)
            {
                // No bloquea el registro nuevo; a lo mucho queda un documento huérfano
            }
        }

        var device = await PrepareDeviceAsync(context, uid, keys, progress, ct);
        await _db.CreateAsync(device.DocumentPath, device.Fields, ct);
        _devices.Save(uid, device.Local);
    }

    /// <summary>Registro completo = perfil y copia de recuperación (se guardan juntos).</summary>
    private async Task<bool> IsRegistrationCompleteAsync(string uid, CancellationToken ct) =>
        await _db.GetAsync(FirestorePaths.Usuario(uid), ct) is not null
        && await _db.GetAsync(FirestorePaths.Recuperacion(uid), ct) is not null;

    /// <summary>
    /// El correo ya tiene cuenta en Firebase. Si la contraseña es la misma (el inicio de sesión
    /// funciona) y el registro no se terminó, se retoma; si no, se pide iniciar sesión.
    /// </summary>
    private async Task ResumeExistingRegistrationAsync(string email, MasterKeys master, CancellationToken ct)
    {
        try
        {
            await _auth.SignInAsync(email, master.AuthKey, ct);
        }
        catch (FirebaseAuthException e) when (e.Code is "INVALID_LOGIN_CREDENTIALS" or "INVALID_PASSWORD")
        {
            throw new AccountException("Ya existe una cuenta con ese correo. Si es tuya, inicia sesión con tu contraseña maestra.");
        }

        // Sin verificar, el registro no puede estar completo (y las reglas no dejan leer el perfil):
        // se manda un enlace nuevo, porque el anterior pudo caducar, y se sigue en el paso 2.
        if (!await _auth.IsEmailVerifiedAsync(ct))
        {
            await _auth.SendEmailVerificationAsync(ct);
            return;
        }

        if (await IsRegistrationCompleteAsync(_auth.RequireSession().Uid, ct))
        {
            _auth.SignOut();
            throw new AccountException("Esa cuenta ya está registrada. Inicia sesión normalmente.");
        }
    }

    private async Task EnsurePersonalVaultAsync(VaultSession session, CancellationToken ct)
    {
        string path = FirestorePaths.BovedaPersonal(session.Uid);
        var vault = await _db.GetAsync(path, ct);
        if (!string.IsNullOrEmpty(vault?.GetString("sobre_digital_personal"))) return;

        using var vaultKey = SymmetricKey.Generate();
        await _db.SetAsync(path, new Dictionary<string, object?>
        {
            ["sobre_digital_personal"] = DigitalEnvelope.Seal(vaultKey, session.Keys.ExportPublicKeyPem()),
            ["fecha_creacion"] = DateTimeOffset.UtcNow
        }, ct);
    }
}

/// <summary>Pasos del inicio de sesión que se le avisan a la pantalla.</summary>
public enum LoginStage
{
    /// <summary>La contraseña maestra es correcta (Firebase aceptó la AuthKey derivada).</summary>
    PasswordAccepted,

    /// <summary>La huella firmó el reto y con eso se abrió la llave privada de este equipo.</summary>
    FingerprintAccepted
}

/// <summary>Pasos del final del registro que se le avisan a la pantalla.</summary>
public enum RegistrationStage
{
    /// <summary>El correo ya está verificado: empieza el registro del equipo.</summary>
    EmailVerified,

    /// <summary>Windows va a pedir la huella para crear la llave en el chip (TPM).</summary>
    FirstFingerprint,

    /// <summary>Windows va a pedir la huella otra vez para firmar el reto.</summary>
    SecondFingerprint,

    /// <summary>Las dos huellas listas: se guarda la copia de recuperación y la bóveda personal.</summary>
    Finishing
}

/// <summary>Pasos de la entrada con código de recuperación que se le avisan a la pantalla.</summary>
public enum RecoveryStage
{
    /// <summary>La contraseña maestra es correcta.</summary>
    PasswordAccepted,

    /// <summary>El código abrió la copia de recuperación de la llave privada.</summary>
    CodeAccepted,

    /// <summary>Windows va a pedir la huella para crear la llave de este equipo.</summary>
    FirstFingerprint,

    /// <summary>Windows va a pedir la huella otra vez para firmar el reto.</summary>
    SecondFingerprint,

    /// <summary>Este equipo quedó registrado de nuevo.</summary>
    DeviceRegistered
}

/// <summary>IProgress que llama directo al callback (sin cambiar de hilo); para traducir pasos entre enums.</summary>
internal sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
