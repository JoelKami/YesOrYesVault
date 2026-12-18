using System.Security.Cryptography;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Infrastructure.Firebase;
using YesOrYesVault.Infrastructure.Firestore;

namespace YesOrYesVault.Infrastructure.Account;

/// <summary>Pasos del cambio de contraseña maestra, para mostrarlos en pantalla.</summary>
public enum PasswordChangeStage
{
    /// <summary>Se comprueba la contraseña actual con Firebase.</summary>
    Verifying,

    /// <summary>Se pide la huella para volver a cifrar la llave de este equipo.</summary>
    Fingerprint,

    /// <summary>Se guardan las copias nuevas y se cambia la contraseña en Firebase.</summary>
    Saving
}

/// <param name="RecoveryCode">Código de recuperación nuevo: se muestra una sola vez.</param>
/// <param name="Completed">
/// false = la contraseña ya cambió pero no se terminó de limpiar (paso 3); se completa sola en el
/// siguiente inicio de sesión. El código nuevo es válido de todos modos.
/// </param>
public sealed record PasswordChangeResult(string RecoveryCode, bool Completed);

/// <summary>
/// Cambio de contraseña maestra. La llave privada RSA no cambia: solo se vuelven a cifrar sus copias.
///
/// Firebase Auth y Firestore no se pueden cambiar en una sola operación, así que se hace en 3 pasos
/// para que en ningún momento la cuenta quede sin una contraseña que abra la llave:
/// <list type="number">
/// <item>Firestore: las copias nuevas (este equipo y recuperación) se guardan como
///       <c>llave_privada_pendiente</c>, junto a las actuales, sin tocarlas.</item>
/// <item>Firebase Auth: se cambia la contraseña (AuthKey nueva).</item>
/// <item>Firestore: las pendientes pasan a ser las actuales y se borran los demás equipos
///       (sus copias dependen de su propia huella y no se pueden rehacer desde aquí).</item>
/// </list>
/// Si falla el 1 o el 2, todo sigue con la contraseña anterior. Si falla el 3, al iniciar sesión con la
/// nueva la copia actual no abre, la pendiente sí, y el paso 3 se termina ahí
/// (ver <see cref="UnprotectCurrentOrPending"/> y <see cref="FinishPendingPasswordChangeAsync"/>).
/// </summary>
public sealed partial class AccountService
{
    private const string CopyField = "llave_privada";
    private const string PendingCopyField = "llave_privada_pendiente";

    /// <summary>
    /// Cambia la contraseña maestra. Pide una huella (para obtener el secreto de este equipo) y
    /// devuelve un código de recuperación nuevo: la copia de recuperación también depende de la
    /// contraseña y el código anterior no se guarda en ningún lado.
    /// </summary>
    public async Task<PasswordChangeResult> ChangeMasterPasswordAsync(
        VaultSession session, string currentPassword, string newPassword,
        IProgress<PasswordChangeStage>? progress = null, CancellationToken ct = default)
    {
        if (newPassword.Length < MinPasswordLength)
            throw new AccountException($"La contraseña nueva debe tener al menos {MinPasswordLength} caracteres.");
        if (newPassword == currentPassword)
            throw new AccountException("La contraseña nueva tiene que ser distinta de la actual.");

        string uid = session.Uid;
        var local = _devices.Get(uid)
                    ?? throw new AccountException("Este equipo no está registrado. Vuelve a iniciar sesión.");

        // ─── Contraseña actual ───────────────────────────────────────────────
        // Volver a entrar sirve para comprobarla y deja el inicio de sesión "reciente",
        // que Firebase exige para cambiar la contraseña.
        progress?.Report(PasswordChangeStage.Verifying);
        using var current = await MasterKeyDerivation.DeriveAsync(currentPassword, session.Email, ct: ct);
        try
        {
            await _auth.SignInAsync(session.Email, current.AuthKey, ct);
        }
        catch (FirebaseAuthException e) when (e.Code is "INVALID_LOGIN_CREDENTIALS" or "INVALID_PASSWORD")
        {
            throw new AccountException("La contraseña actual es incorrecta.");
        }

        using var next = await MasterKeyDerivation.DeriveAsync(newPassword, session.Email, ct: ct);

        // ─── Copias nuevas (en memoria) ──────────────────────────────────────
        string devicePath = FirestorePaths.Dispositivo(uid, local.DeviceId);
        var device = await _db.GetAsync(devicePath, ct)
                     ?? throw new AccountException("Este equipo ya no tiene acceso. Vuelve a iniciar sesión.");
        byte[] challenge = Convert.FromBase64String(device.GetString("reto")
            ?? throw new AccountException("El registro de este equipo está dañado."));

        progress?.Report(PasswordChangeStage.Fingerprint);
        byte[] secret = await _hello.DeriveSecretAsync(local.KeyName, challenge, ct); // la única huella del cambio

        string recoveryCode = RecoveryCode.Generate();
        EncryptedPayload deviceBlob;
        EncryptedPayload recoveryBlob;
        try
        {
            string deviceContext = PrivateKeyProtector.DeviceContext(uid, local.DeviceId);

            // Comprobación: con la contraseña actual y esta huella debe abrirse la copia actual.
            // Si no, la copia nueva quedaría cifrada con un secreto equivocado.
            using (var check = PrivateKeyProtector.Unprotect(
                       EncryptedPayloadMapper.FromMap(device.GetMap(CopyField)), current.EncryptionKey, secret, deviceContext))
            {
                if (check.ExportPublicKeyPem() != session.Keys.ExportPublicKeyPem())
                    throw new AccountException("La llave de este equipo no coincide con la de la sesión.");
            }

            deviceBlob = PrivateKeyProtector.Protect(session.Keys, next.EncryptionKey, secret, deviceContext);

            byte[] codeBytes = RecoveryCode.Parse(recoveryCode);
            try
            {
                recoveryBlob = PrivateKeyProtector.Protect(
                    session.Keys, next.EncryptionKey, codeBytes, PrivateKeyProtector.RecoveryContext(uid));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(codeBytes);
            }
        }
        catch (CryptographicException)
        {
            throw new AccountException("No se pudo abrir la llave de este equipo con la contraseña actual.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }

        progress?.Report(PasswordChangeStage.Saving);

        // ─── Paso 1: copias pendientes, junto a las actuales ─────────────────
        string[] pendingMask = [PendingCopyField];
        await _db.CommitAsync(
        [
            new FirestoreWrite.Set(devicePath, new Dictionary<string, object?>
            {
                [PendingCopyField] = EncryptedPayloadMapper.ToMap(deviceBlob)
            }) { UpdateMask = pendingMask, MustExist = true },
            new FirestoreWrite.Set(FirestorePaths.Recuperacion(uid), new Dictionary<string, object?>
            {
                [PendingCopyField] = EncryptedPayloadMapper.ToMap(recoveryBlob)
            }) { UpdateMask = pendingMask, MustExist = true }
        ], ct);

        // ─── Paso 2: contraseña nueva en Firebase ────────────────────────────
        await UpdateFirebasePasswordAsync(session.Email, current.AuthKey, next.AuthKey, ct);

        // ─── Paso 3: pendientes → actuales; fuera los demás equipos ──────────
        // Si falla, la contraseña ya cambió: se termina al iniciar sesión y el código nuevo ya vale.
        try
        {
            await FinishPendingPasswordChangeAsync(uid, ct);
            return new PasswordChangeResult(recoveryCode, Completed: true);
        }
        catch (Exception e) when (e is FirestoreException or HttpRequestException or TaskCanceledException)
        {
            return new PasswordChangeResult(recoveryCode, Completed: false);
        }
    }

    /// <summary>
    /// Paso 2. Si Firebase no responde bien, puede que el cambio sí se haya aplicado y solo se perdiera
    /// la respuesta: se comprueba entrando con la AuthKey nueva antes de darlo por fallido.
    /// </summary>
    private async Task UpdateFirebasePasswordAsync(string email, string currentAuthKey, string newAuthKey, CancellationToken ct)
    {
        try
        {
            await _auth.UpdatePasswordAsync(newAuthKey, ct);
            return;
        }
        catch (Exception e) when (e is FirebaseAuthException or HttpRequestException or TaskCanceledException)
        {
            // se comprueba abajo qué contraseña quedó
        }

        try
        {
            await _auth.SignInAsync(email, newAuthKey, ct);
            return; // sí se aplicó
        }
        catch (Exception e) when (e is FirebaseAuthException or HttpRequestException or TaskCanceledException)
        {
            // no se aplicó (o no hay conexión): se intenta dejar la sesión como estaba
        }

        try
        {
            await _auth.SignInAsync(email, currentAuthKey, ct);
        }
        catch (Exception e) when (e is FirebaseAuthException or HttpRequestException or TaskCanceledException)
        {
            // sin conexión: la sesión de Firebase se renovará al volver a iniciar sesión
        }

        throw new AccountException(
            "No se pudo cambiar la contraseña. Sigue siendo la misma de antes; se puede intentar otra vez.");
    }

    /// <summary>
    /// Paso 3 (también se llama al iniciar sesión si quedó a medias). En un solo commit:
    /// cada copia pendiente reemplaza a la actual y los equipos sin copia pendiente se borran
    /// (su copia sigue cifrada con la contraseña anterior).
    /// </summary>
    private async Task FinishPendingPasswordChangeAsync(string uid, CancellationToken ct)
    {
        var devices = await _db.ListAsync($"{FirestorePaths.Usuario(uid)}/dispositivos", ct);
        var recovery = await _db.GetAsync(FirestorePaths.Recuperacion(uid), ct);

        string[] promoteMask = [CopyField, PendingCopyField]; // el pendiente está en la máscara pero no en los campos → se borra
        var writes = new List<FirestoreWrite>();

        foreach (var device in devices)
        {
            if (HasPendingCopy(device))
            {
                writes.Add(new FirestoreWrite.Set(device.Path, new Dictionary<string, object?>
                {
                    [CopyField] = PendingCopyMap(device)
                }) { UpdateMask = promoteMask, MustExist = true });
            }
            else
            {
                writes.Add(new FirestoreWrite.Delete(device.Path));
            }
        }

        if (recovery is not null && HasPendingCopy(recovery))
        {
            writes.Add(new FirestoreWrite.Set(recovery.Path, new Dictionary<string, object?>
            {
                [CopyField] = PendingCopyMap(recovery),
                ["fecha_creacion"] = DateTimeOffset.UtcNow
            }) { UpdateMask = [CopyField, PendingCopyField, "fecha_creacion"], MustExist = true });
        }

        if (writes.Count > 0) await _db.CommitAsync(writes, ct);
    }

    /// <summary>
    /// Abre la copia actual; si no abre y hay una pendiente, prueba con esa
    /// (<paramref name="usedPending"/> = true: hay un cambio de contraseña por terminar).
    /// </summary>
    private static UserKeyPair UnprotectCurrentOrPending(
        FirestoreDocument doc, SymmetricKey encryptionKey, ReadOnlySpan<byte> secondFactor, string context,
        out bool usedPending)
    {
        usedPending = false;
        try
        {
            return PrivateKeyProtector.Unprotect(
                EncryptedPayloadMapper.FromMap(doc.GetMap(CopyField)), encryptionKey, secondFactor, context);
        }
        catch (CryptographicException) when (HasPendingCopy(doc))
        {
            var keys = PrivateKeyProtector.Unprotect(
                EncryptedPayloadMapper.FromMap(doc.GetMap(PendingCopyField)), encryptionKey, secondFactor, context);
            usedPending = true;
            return keys;
        }
    }

    private static bool HasPendingCopy(FirestoreDocument doc) =>
        doc.Fields.TryGetValue(PendingCopyField, out var value) && value is not null;

    /// <summary>La copia pendiente en el formato de escritura (se vuelve a mapear tal cual).</summary>
    private static Dictionary<string, object?> PendingCopyMap(FirestoreDocument doc) =>
        EncryptedPayloadMapper.ToMap(EncryptedPayloadMapper.FromMap(doc.GetMap(PendingCopyField)));
}
