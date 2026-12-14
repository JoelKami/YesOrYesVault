using System.Security.Cryptography;
using System.Text.Json;
using YesOrYesVault.Core.Crypto;

namespace YesOrYesVault.Core.Vault;

/// <summary>
/// Cifra cualquier ítem de una bóveda (credencial, categoría…) como JSON con AES-256-GCM.
/// Los bytes del JSON en claro se limpian de la memoria en cuanto se usan.
/// </summary>
public static class VaultItemCipher
{
    public static EncryptedPayload Encrypt<T>(T item, SymmetricKey vaultKey, string associatedData)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(item);
        try
        {
            return AesGcmCipher.Encrypt(json, vaultKey, associatedData);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
        }
    }

    /// <summary>
    /// Lanza <see cref="CryptographicException"/> si la clave o el associatedData no coinciden,
    /// o si el contenido fue alterado.
    /// </summary>
    public static T Decrypt<T>(EncryptedPayload payload, SymmetricKey vaultKey, string associatedData)
    {
        byte[] json = AesGcmCipher.Decrypt(payload, vaultKey, associatedData);
        try
        {
            return JsonSerializer.Deserialize<T>(json)
                   ?? throw new CryptographicException("El ítem descifrado está vacío.");
        }
        catch (JsonException e)
        {
            throw new CryptographicException("El ítem descifrado no tiene un formato válido.", e);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
        }
    }
}
