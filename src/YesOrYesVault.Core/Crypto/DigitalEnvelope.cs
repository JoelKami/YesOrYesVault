using System.Security.Cryptography;

namespace YesOrYesVault.Core.Crypto;

/// <summary>
/// Sobre digital: una clave AES cifrada con la llave pública RSA de su destinatario (RSA-OAEP).
///
/// Bóveda personal: la clave de la bóveda se sella con la pública del dueño (sobre_digital_personal).
/// Bóveda compartida: la Clave_Grupo_AES se sella con la pública de cada miembro (sobres_digitales[uid]).
/// Para agregar a alguien, un miembro abre SU sobre y vuelve a sellar la clave para el nuevo.
///
/// Nota: OAEP con SHA-256 y MGF1-SHA-256. Es distinto de la versión Android (MGF1-SHA-1),
/// así que los sobres de Android NO son compatibles; la base se recrea desde cero.
/// </summary>
public static class DigitalEnvelope
{
    private static readonly RSAEncryptionPadding Padding = RSAEncryptionPadding.OaepSHA256;

    /// <summary>Sella <paramref name="key"/> para el dueño de <paramref name="recipientPublicKeyPem"/>. Devuelve Base64.</summary>
    public static string Seal(SymmetricKey key, string recipientPublicKeyPem)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(recipientPublicKeyPem);

        if (rsa.KeySize < CryptoConstants.RsaMinKeySizeBits)
            throw new CryptographicException("La llave pública del destinatario es demasiado corta.");

        byte[] keyBytes = key.Span.ToArray();
        try
        {
            return Convert.ToBase64String(rsa.Encrypt(keyBytes, Padding));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyBytes);
        }
    }

    /// <summary>Abre un sobre con la llave privada de su dueño y devuelve la clave AES.</summary>
    public static SymmetricKey Open(string envelope, UserKeyPair owner)
    {
        byte[] keyBytes = owner.Rsa.Decrypt(Convert.FromBase64String(envelope), Padding);
        try
        {
            return SymmetricKey.FromBytes(keyBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyBytes);
        }
    }
}
