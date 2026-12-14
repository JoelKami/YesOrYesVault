using System.Security.Cryptography;
using System.Text;
using Windows.Security.Credentials;
using Windows.Security.Cryptography;
using Windows.Storage.Streams;
using YesOrYesVault.Core.Abstractions;
using YesOrYesVault.Core.Crypto;

namespace YesOrYesVault.Infrastructure.Hardware;

/// <summary>Error de Windows Hello con un mensaje para mostrar al usuario.</summary>
public sealed class HardwareKeyException(KeyCredentialStatus status, string message) : Exception(message)
{
    public KeyCredentialStatus Status { get; } = status;
    public bool UserCanceled => Status == KeyCredentialStatus.UserCanceled;
}

/// <summary>
/// Segundo factor con Windows Hello + TPM (validado en el POC):
/// la llave RSA vive en el TPM, la firma RSA-PKCS#1 v1.5 del reto es determinista,
/// y de esa firma se deriva el secreto_chip con HKDF.
/// </summary>
public sealed class WindowsHelloKeyProvider : IHardwareKeyProvider
{
    private static readonly byte[] SecretInfo =
        Encoding.UTF8.GetBytes(CryptoConstants.HkdfInfoPrefix + "secreto_chip");

    public async Task<bool> IsAvailableAsync() => await KeyCredentialManager.IsSupportedAsync();

    public async Task<bool> HasKeyAsync(string keyName) =>
        (await KeyCredentialManager.OpenAsync(keyName)).Status == KeyCredentialStatus.Success;

    /// <summary>
    /// Crea la llave en el TPM (pide la huella). Si ya existía una con ese nombre la reemplaza,
    /// lo que invalida la copia de la llave privada cifrada con la anterior: solo se llama
    /// al registrar este equipo.
    /// </summary>
    public async Task CreateKeyAsync(string keyName, CancellationToken ct = default)
    {
        var result = await KeyCredentialManager
            .RequestCreateAsync(keyName, KeyCredentialCreationOption.ReplaceExisting)
            .AsTask(ct);

        if (result.Status != KeyCredentialStatus.Success)
            throw ToException(result.Status);
    }

    public async Task<byte[]> DeriveSecretAsync(string keyName, byte[] challenge, CancellationToken ct = default)
    {
        var opened = await KeyCredentialManager.OpenAsync(keyName).AsTask(ct);
        if (opened.Status != KeyCredentialStatus.Success)
            throw ToException(opened.Status);

        var signed = await opened.Credential
            .RequestSignAsync(CryptographicBuffer.CreateFromByteArray(challenge))
            .AsTask(ct);
        if (signed.Status != KeyCredentialStatus.Success)
            throw ToException(signed.Status);

        byte[] signature = ToBytes(signed.Result);
        try
        {
            return HKDF.DeriveKey(HashAlgorithmName.SHA256, signature, 32, salt: challenge, info: SecretInfo);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(signature);
        }
    }

    public async Task DeleteKeyAsync(string keyName) => await KeyCredentialManager.DeleteAsync(keyName);

    private static byte[] ToBytes(IBuffer buffer)
    {
        CryptographicBuffer.CopyToByteArray(buffer, out byte[] bytes);
        return bytes;
    }

    private static HardwareKeyException ToException(KeyCredentialStatus status) => new(status, status switch
    {
        KeyCredentialStatus.UserCanceled => "Cancelaste la verificación con Windows Hello.",
        KeyCredentialStatus.NotFound => "Este equipo no está registrado en tu cuenta. Usa tu código de recuperación.",
        KeyCredentialStatus.SecurityDeviceLocked => "Windows Hello está bloqueado por demasiados intentos. Desbloquéalo con tu PIN.",
        KeyCredentialStatus.UserPrefersPassword => "Se canceló Windows Hello. La huella es obligatoria para entrar.",
        KeyCredentialStatus.CredentialAlreadyExists => "Ya existe una llave de Windows Hello con ese nombre.",
        _ => $"Error de Windows Hello ({status})."
    });
}
