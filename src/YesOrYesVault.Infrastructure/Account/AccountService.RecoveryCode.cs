using System.Security.Cryptography;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Infrastructure.Firebase;
using YesOrYesVault.Infrastructure.Firestore;

namespace YesOrYesVault.Infrastructure.Account;

/// <param name="RecoveryCode">Código nuevo: se muestra una sola vez.</param>
/// <param name="CreatedAt">Fecha que queda en <c>privado/recuperacion.fecha_creacion</c>.</param>
public sealed record RecoveryCodeResult(string RecoveryCode, DateTimeOffset CreatedAt);

/// <summary>
/// Código de recuperación nuevo. La copia de recuperación es
/// <c>KEK = HKDF(EncryptionKey ‖ código)</c>: con la contraseña actual (para la EncryptionKey) y un
/// código nuevo se vuelve a cifrar la llave privada, que ya está en memoria. No toca Firebase,
/// ni la huella, ni los demás equipos. Es una sola escritura: o queda el código nuevo o sigue el anterior.
/// </summary>
public sealed partial class AccountService
{
    public async Task<RecoveryCodeResult> RegenerateRecoveryCodeAsync(
        VaultSession session, string password, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(password))
            throw new AccountException("Escribe tu contraseña maestra.");

        using var master = await MasterKeyDerivation.DeriveAsync(password, session.Email, ct: ct);

        // Se comprueba la contraseña con Firebase: con una equivocada, la copia quedaría cifrada con
        // una EncryptionKey que no corresponde y el código nuevo no serviría el día que se necesite.
        try
        {
            await _auth.SignInAsync(session.Email, master.AuthKey, ct);
        }
        catch (FirebaseAuthException e) when (e.Code is "INVALID_LOGIN_CREDENTIALS" or "INVALID_PASSWORD")
        {
            throw new AccountException("La contraseña maestra es incorrecta.");
        }

        string recoveryCode = RecoveryCode.Generate();
        byte[] codeBytes = RecoveryCode.Parse(recoveryCode);
        EncryptedPayload blob;
        try
        {
            blob = PrivateKeyProtector.Protect(
                session.Keys, master.EncryptionKey, codeBytes, PrivateKeyProtector.RecoveryContext(session.Uid));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(codeBytes);
        }

        // El pendiente va en la máscara sin valor → se borra (restos de un cambio de contraseña
        // que falló en el paso 2: cifrado con una contraseña que nunca se aplicó)
        var createdAt = DateTimeOffset.UtcNow;
        await _db.CommitAsync(
        [
            new FirestoreWrite.Set(FirestorePaths.Recuperacion(session.Uid), new Dictionary<string, object?>
            {
                [CopyField] = EncryptedPayloadMapper.ToMap(blob),
                ["fecha_creacion"] = createdAt
            }) { UpdateMask = [CopyField, PendingCopyField, "fecha_creacion"], MustExist = true }
        ], ct);

        return new RecoveryCodeResult(recoveryCode, createdAt);
    }
}
