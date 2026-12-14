using System.Security.Cryptography;
using YesOrYesVault.Core.Abstractions;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Core.Vault;
using YesOrYesVault.Infrastructure.Firebase;
using YesOrYesVault.Infrastructure.Firestore;

namespace YesOrYesVault.Infrastructure.Account;

/// <summary>
/// Orquesta los flujos de cuenta uniendo la cripto de Core con Firebase y Windows Hello:
/// registro, verificación de correo, inicio de sesión y alta de equipo con código de recuperación.
/// </summary>
public sealed class AccountService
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

    /// <summary>Paso 1: crea la cuenta en Firebase (con el AuthKey) y manda el correo de verificación.</summary>
    public async Task<AccountContext> StartRegistrationAsync(string email, string password, CancellationToken ct = default)
    {
        email = email.Trim();
        if (password.Length < MinPasswordLength)
            throw new AccountException($"La contraseña maestra debe tener al menos {MinPasswordLength} caracteres.");

        var master = await MasterKeyDerivation.DeriveAsync(password, email, ct: ct);
        try
        {
            await _auth.SignUpAsync(email, master.AuthKey, ct);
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
    /// Paso 2 (con el correo ya verificado): genera llaves, perfil, registra este equipo
    /// con Windows Hello y crea la copia de recuperación. Devuelve el código de recuperación,
    /// que se muestra UNA sola vez.
    /// </summary>
    public async Task<(VaultSession Session, string RecoveryCode)> CompleteRegistrationAsync(
        AccountContext context, string nombreCompleto, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nombreCompleto))
            throw new AccountException("Escribe tu nombre.");
        if (!await _auth.IsEmailVerifiedAsync(ct))
            throw new AccountException("Todavía no verificas tu correo. Abre el enlace que te enviamos.");
        if (!await _hello.IsAvailableAsync())
            throw new AccountException("Configura Windows Hello (huella o PIN) en Configuración → Cuentas → Opciones de inicio de sesión.");

        var fb = _auth.RequireSession();
        string uid = fb.Uid, dominio = fb.Domain;
        var now = DateTimeOffset.UtcNow;

        // ¿Somos los primeros de esta empresa? → ADMIN
        bool isFirst = false;
        if (await _db.GetAsync(FirestorePaths.Empresa(dominio), ct) is null)
        {
            try
            {
                await _db.CreateAsync(FirestorePaths.Empresa(dominio), new Dictionary<string, object?>
                {
                    ["dominio"] = dominio,
                    ["nombre"] = dominio,
                    ["creado_por_uid"] = uid,
                    ["fecha_creacion"] = now
                }, ct);
                isFirst = true;
            }
            catch (FirestoreException e) when (e.IsPreconditionFailed)
            {
                // Otra persona creó la empresa justo al mismo tiempo: entramos como MEMBER
            }
        }

        string rol = isFirst ? "ADMIN" : "MEMBER";
        var keys = UserKeyPair.Generate();
        try
        {
            await _db.CreateAsync(FirestorePaths.Usuario(dominio, uid), new Dictionary<string, object?>
            {
                ["email"] = fb.Email,
                ["nombre_completo"] = nombreCompleto.Trim(),
                ["rol"] = rol,
                ["public_key"] = keys.ExportPublicKeyPem(),
                ["activo"] = isFirst,
                ["fecha_registro"] = now
            }, ct);

            await RegisterThisDeviceAsync(context, uid, dominio, keys, ct);

            string recoveryCode = RecoveryCode.Generate();
            byte[] codeBytes = RecoveryCode.Parse(recoveryCode);
            try
            {
                var blob = PrivateKeyProtector.Protect(
                    keys, context.Master.EncryptionKey, codeBytes, PrivateKeyProtector.RecoveryContext(uid));

                await _db.SetAsync(FirestorePaths.Recuperacion(dominio, uid), new Dictionary<string, object?>
                {
                    ["llave_privada"] = ToMap(blob),
                    ["fecha_creacion"] = now
                }, ct);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(codeBytes);
            }

            var session = new VaultSession(uid, fb.Email, dominio, nombreCompleto.Trim(), rol, keys);

            if (isFirst)
            {
                await EnsurePersonalVaultAsync(session, ct);
                await CreateGeneralSharedVaultAsync(session, ct);
            }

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

    public async Task<LoginResult> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        email = email.Trim();
        var master = await MasterKeyDerivation.DeriveAsync(password, email, ct: ct);
        var context = new AccountContext(email, master);
        try
        {
            await _auth.SignInAsync(email, master.AuthKey, ct);

            if (!await _auth.IsEmailVerifiedAsync(ct))
                return new LoginResult(LoginStatus.EmailNotVerified, Context: context);

            var fb = _auth.RequireSession();
            var user = await _db.GetAsync(FirestorePaths.Usuario(fb.Domain, fb.Uid), ct);
            if (user is null)
                return new LoginResult(LoginStatus.RegistrationIncomplete, Context: context);

            // ¿Este equipo está registrado y sigue vigente?
            var local = _devices.Get(fb.Uid);
            var device = local is null
                ? null
                : await _db.GetAsync(FirestorePaths.Dispositivo(fb.Domain, fb.Uid, local.DeviceId), ct);

            if (local is null || device is null || !await _hello.HasKeyAsync(local.KeyName))
            {
                _devices.Remove(fb.Uid);
                return new LoginResult(LoginStatus.DeviceNotRegistered, Context: context);
            }

            // Huella → secreto_chip → KEK → llave privada
            byte[] challenge = Convert.FromBase64String(device.GetString("reto")
                ?? throw new AccountException("El registro de este equipo está dañado. Usa tu código de recuperación."));
            byte[] secret = await _hello.DeriveSecretAsync(local.KeyName, challenge, ct);

            UserKeyPair keys;
            try
            {
                keys = PrivateKeyProtector.Unprotect(
                    FromMap(device.GetMap("llave_privada")),
                    master.EncryptionKey,
                    secret,
                    PrivateKeyProtector.DeviceContext(fb.Uid, local.DeviceId));
            }
            catch (CryptographicException)
            {
                throw new AccountException("No se pudo abrir tu llave en este equipo. Usa tu código de recuperación.");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(secret);
            }

            try
            {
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
    /// Inicio de sesión con contraseña + código de recuperación, sin huella.
    /// Sirve cuando la huella de este equipo ya no funciona (Windows reinstalado, Hello reconfigurado...):
    /// abre la llave con el código y vuelve a registrar este equipo con Windows Hello.
    /// </summary>
    public async Task<LoginResult> LoginWithRecoveryCodeAsync(
        string email, string password, string recoveryCode, CancellationToken ct = default)
    {
        email = email.Trim();
        var master = await MasterKeyDerivation.DeriveAsync(password, email, ct: ct);
        var context = new AccountContext(email, master);
        try
        {
            await _auth.SignInAsync(email, master.AuthKey, ct);

            if (!await _auth.IsEmailVerifiedAsync(ct))
                return new LoginResult(LoginStatus.EmailNotVerified, Context: context);

            var fb = _auth.RequireSession();
            if (await _db.GetAsync(FirestorePaths.Usuario(fb.Domain, fb.Uid), ct) is null)
                return new LoginResult(LoginStatus.RegistrationIncomplete, Context: context);

            return await RecoverOnThisDeviceAsync(context, recoveryCode, ct);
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
        AccountContext context, string recoveryCode, CancellationToken ct = default)
    {
        var fb = _auth.RequireSession();
        var user = await _db.GetAsync(FirestorePaths.Usuario(fb.Domain, fb.Uid), ct)
                   ?? throw new AccountException("Tu cuenta no tiene perfil. Completa el registro.");
        var recovery = await _db.GetAsync(FirestorePaths.Recuperacion(fb.Domain, fb.Uid), ct)
                       ?? throw new AccountException("Tu cuenta no tiene copia de recuperación.");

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
        try
        {
            keys = PrivateKeyProtector.Unprotect(
                FromMap(recovery.GetMap("llave_privada")),
                context.Master.EncryptionKey,
                codeBytes,
                PrivateKeyProtector.RecoveryContext(fb.Uid));
        }
        catch (CryptographicException)
        {
            throw new AccountException("El código de recuperación es incorrecto.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(codeBytes);
        }

        try
        {
            if (!await _hello.IsAvailableAsync())
                throw new AccountException("Configura Windows Hello en este equipo para poder registrarlo.");

            await RegisterThisDeviceAsync(context, fb.Uid, fb.Domain, keys, ct);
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

        // Defensa extra: la llave que abrimos debe corresponder a la pública publicada
        if (user.GetString("public_key") != keys.ExportPublicKeyPem())
            throw new AccountException("Tu llave no coincide con la registrada en tu perfil. Contacta al administrador.");

        var session = new VaultSession(
            fb.Uid,
            fb.Email,
            fb.Domain,
            user.GetString("nombre_completo") ?? fb.Email,
            user.GetString("rol") ?? "MEMBER",
            keys);

        context.Dispose();

        if (user.GetBool("activo") != true)
        {
            SignOut(session);
            return new LoginResult(LoginStatus.PendingApproval);
        }

        await EnsurePersonalVaultAsync(session, ct);
        return new LoginResult(LoginStatus.Unlocked, Session: session);
    }

    private async Task RegisterThisDeviceAsync(
        AccountContext context, string uid, string dominio, UserKeyPair keys, CancellationToken ct)
    {
        string deviceId = Guid.NewGuid().ToString("N");
        string keyName = $"YesOrYesVault_{uid}";

        // Si este equipo ya tenía un registro anterior, se elimina: su llave de Windows Hello
        // se va a reemplazar y esa copia cifrada quedaría inservible.
        var previous = _devices.Get(uid);
        if (previous is not null)
        {
            try
            {
                await _db.DeleteAsync(FirestorePaths.Dispositivo(dominio, uid, previous.DeviceId), ct);
            }
            catch (FirestoreException)
            {
                // No bloquea el registro nuevo; a lo mucho queda un documento huérfano
            }
        }

        await _hello.CreateKeyAsync(keyName, ct);                    // huella #1: crear la llave en el TPM
        byte[] challenge = RandomNumberGenerator.GetBytes(32);
        byte[] secret = await _hello.DeriveSecretAsync(keyName, challenge, ct); // huella #2: firmar el reto
        try
        {
            var blob = PrivateKeyProtector.Protect(
                keys, context.Master.EncryptionKey, secret, PrivateKeyProtector.DeviceContext(uid, deviceId));

            await _db.CreateAsync(FirestorePaths.Dispositivo(dominio, uid, deviceId), new Dictionary<string, object?>
            {
                ["nombre"] = Environment.MachineName,
                ["reto"] = Convert.ToBase64String(challenge),
                ["llave_privada"] = ToMap(blob),
                ["fecha_registro"] = DateTimeOffset.UtcNow
            }, ct);

            _devices.Save(uid, new LocalDevice(deviceId, keyName));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    private async Task EnsurePersonalVaultAsync(VaultSession session, CancellationToken ct)
    {
        string path = FirestorePaths.BovedaPersonal(session.Domain, session.Uid);
        var vault = await _db.GetAsync(path, ct);
        if (!string.IsNullOrEmpty(vault?.GetString("sobre_digital_personal"))) return;

        using var vaultKey = SymmetricKey.Generate();
        await _db.SetAsync(path, new Dictionary<string, object?>
        {
            ["sobre_digital_personal"] = DigitalEnvelope.Seal(vaultKey, session.Keys.ExportPublicKeyPem()),
            ["fecha_creacion"] = DateTimeOffset.UtcNow
        }, ct);
    }

    private async Task CreateGeneralSharedVaultAsync(VaultSession admin, CancellationToken ct)
    {
        using var groupKey = SymmetricKey.Generate();
        string scope = VaultAad.SharedScope(admin.Domain, "general");
        var encryptedName = VaultItemCipher.Encrypt(new VaultInfoData("General"), groupKey, VaultAad.VaultInfo(scope));

        await _db.CreateAsync(FirestorePaths.BovedaCompartida(admin.Domain, "general"), new Dictionary<string, object?>
        {
            ["nombre_cifrado"] = ToMap(encryptedName),
            ["creador_uid"] = admin.Uid,
            ["miembros"] = new List<object?> { admin.Uid },
            ["sobres_digitales"] = new Dictionary<string, object?>
            {
                [admin.Uid] = DigitalEnvelope.Seal(groupKey, admin.Keys.ExportPublicKeyPem())
            },
            ["version_clave"] = 1L,
            ["fecha_creacion"] = DateTimeOffset.UtcNow
        }, ct);
    }

    private static Dictionary<string, object?> ToMap(EncryptedPayload payload) => new()
    {
        ["cipherText"] = payload.CipherText,
        ["iv"] = payload.Iv
    };

    private static EncryptedPayload FromMap(IReadOnlyDictionary<string, object?> map) =>
        new(map.GetValueOrDefault("cipherText") as string ?? throw new AccountException("Llave cifrada incompleta."),
            map.GetValueOrDefault("iv") as string ?? throw new AccountException("Llave cifrada incompleta."));
}
