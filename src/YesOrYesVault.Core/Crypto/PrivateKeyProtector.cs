using System.Security.Cryptography;
using System.Text;

namespace YesOrYesVault.Core.Crypto;

/// <summary>
/// Cifra la llave privada RSA del usuario para guardarla en Firestore.
///
/// KEK = HKDF( EncryptionKey de la contraseña ‖ segundo factor, info = contexto )
///
/// El segundo factor es:
/// <list type="bullet">
/// <item>Por equipo: el secreto_chip que sale de la firma de Windows Hello (contexto <see cref="DeviceContext"/>).</item>
/// <item>Recuperación: los bytes del código de recuperación (contexto <see cref="RecoveryContext"/>).</item>
/// </list>
/// El contexto también va como associatedData de AES-GCM, así que un blob copiado
/// a otro usuario o a otro dispositivo no se puede descifrar.
/// </summary>
public static class PrivateKeyProtector
{
    public static string DeviceContext(string uid, string deviceId) => $"device|{uid}|{deviceId}";
    public static string RecoveryContext(string uid) => $"recovery|{uid}";

    public static EncryptedPayload Protect(
        UserKeyPair keyPair, SymmetricKey masterEncryptionKey, ReadOnlySpan<byte> secondFactor, string context)
    {
        byte[] pkcs8 = keyPair.ExportPkcs8();
        try
        {
            using var kek = DeriveKek(masterEncryptionKey, secondFactor, context);
            return AesGcmCipher.Encrypt(pkcs8, kek, context);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }

    /// <summary>
    /// Lanza <see cref="AuthenticationTagMismatchException"/> si la contraseña, el segundo factor
    /// o el contexto no coinciden con los usados al proteger.
    /// </summary>
    public static UserKeyPair Unprotect(
        EncryptedPayload payload, SymmetricKey masterEncryptionKey, ReadOnlySpan<byte> secondFactor, string context)
    {
        using var kek = DeriveKek(masterEncryptionKey, secondFactor, context);
        byte[] pkcs8 = AesGcmCipher.Decrypt(payload, kek, context);
        try
        {
            return UserKeyPair.FromPkcs8(pkcs8);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }

    private static SymmetricKey DeriveKek(SymmetricKey master, ReadOnlySpan<byte> secondFactor, string context)
    {
        if (secondFactor.Length < 16)
            throw new CryptographicException("El segundo factor es demasiado corto.");

        ReadOnlySpan<byte> masterSpan = master.Span;
        byte[] ikm = new byte[masterSpan.Length + secondFactor.Length];
        byte[]? kek = null;
        try
        {
            masterSpan.CopyTo(ikm);
            secondFactor.CopyTo(ikm.AsSpan(masterSpan.Length));

            kek = HKDF.DeriveKey(
                HashAlgorithmName.SHA256,
                ikm,
                CryptoConstants.AesKeySizeBytes,
                salt: null,
                info: Encoding.UTF8.GetBytes(CryptoConstants.HkdfInfoPrefix + "kek|" + context));

            return SymmetricKey.FromBytes(kek);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(ikm);
            if (kek is not null) CryptographicOperations.ZeroMemory(kek);
        }
    }
}
