namespace YesOrYesVault.Core.Crypto;

/// <summary>
/// Resultado de cifrar con AES-256-GCM. Ambos campos van en Base64.
/// <see cref="CipherText"/> ya incluye el tag de autenticación GCM al final
/// (mismo formato que la versión Android).
/// </summary>
public sealed record EncryptedPayload(string CipherText, string Iv);
