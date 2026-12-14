using System.Security.Cryptography;
using System.Text;

namespace YesOrYesVault.Core.Crypto;

/// <summary>
/// Cifrado de payloads con AES-256-GCM y un nonce nuevo de 12 bytes por operación.
/// <para>
/// <c>associatedData</c> (opcional) se autentica pero no se cifra: úsalo para atar el cifrado
/// a su contexto (por ejemplo <c>"{vaultId}:{credentialId}"</c>) y evitar que alguien mueva
/// un texto cifrado a otro documento.
/// </para>
/// </summary>
public static class AesGcmCipher
{
    public static EncryptedPayload Encrypt(ReadOnlySpan<byte> plain, SymmetricKey key, string? associatedData = null)
    {
        byte[] nonce = RandomNumberGenerator.GetBytes(CryptoConstants.GcmNonceSizeBytes);
        byte[] output = new byte[plain.Length + CryptoConstants.GcmTagSizeBytes];

        using var aes = new AesGcm(key.Span, CryptoConstants.GcmTagSizeBytes);
        aes.Encrypt(
            nonce,
            plain,
            output.AsSpan(0, plain.Length),
            output.AsSpan(plain.Length),
            Aad(associatedData));

        return new EncryptedPayload(Convert.ToBase64String(output), Convert.ToBase64String(nonce));
    }

    public static EncryptedPayload EncryptString(string plainText, SymmetricKey key, string? associatedData = null)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(plainText);
        try
        {
            return Encrypt(bytes, key, associatedData);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>
    /// Descifra y devuelve los bytes en claro. El llamador debe limpiarlos con
    /// <see cref="CryptographicOperations.ZeroMemory"/> al terminar.
    /// Lanza <see cref="AuthenticationTagMismatchException"/> si el texto cifrado,
    /// el nonce o el associatedData fueron alterados, o si la clave es incorrecta.
    /// </summary>
    public static byte[] Decrypt(EncryptedPayload payload, SymmetricKey key, string? associatedData = null)
    {
        byte[] nonce = Convert.FromBase64String(payload.Iv);
        byte[] data = Convert.FromBase64String(payload.CipherText);

        if (nonce.Length != CryptoConstants.GcmNonceSizeBytes || data.Length < CryptoConstants.GcmTagSizeBytes)
            throw new CryptographicException("Payload cifrado con formato inválido.");

        int length = data.Length - CryptoConstants.GcmTagSizeBytes;
        byte[] plain = new byte[length];

        using var aes = new AesGcm(key.Span, CryptoConstants.GcmTagSizeBytes);
        aes.Decrypt(
            nonce,
            data.AsSpan(0, length),
            data.AsSpan(length),
            plain,
            Aad(associatedData));

        return plain;
    }

    public static string DecryptString(EncryptedPayload payload, SymmetricKey key, string? associatedData = null)
    {
        byte[] bytes = Decrypt(payload, key, associatedData);
        try
        {
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static byte[]? Aad(string? associatedData) =>
        associatedData is null ? null : Encoding.UTF8.GetBytes(associatedData);
}
