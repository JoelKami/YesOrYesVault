using System.Security.Cryptography;

namespace YesOrYesVault.Core.Crypto;

/// <summary>
/// Par de llaves RSA del usuario. La pública se sube a Firestore en claro (PEM);
/// la privada solo sale de aquí cifrada mediante <see cref="PrivateKeyProtector"/>.
/// Úsalo con <c>using</c> para liberar la llave al cerrar sesión.
/// </summary>
public sealed class UserKeyPair : IDisposable
{
    private readonly RSA _rsa;

    private UserKeyPair(RSA rsa) => _rsa = rsa;

    public static UserKeyPair Generate() => new(RSA.Create(CryptoConstants.RsaKeySizeBits));

    /// <summary>Reconstruye el par desde la llave privada en formato PKCS#8.</summary>
    public static UserKeyPair FromPkcs8(ReadOnlySpan<byte> pkcs8)
    {
        var rsa = RSA.Create();
        try
        {
            rsa.ImportPkcs8PrivateKey(pkcs8, out _);
            return new UserKeyPair(rsa);
        }
        catch
        {
            rsa.Dispose();
            throw;
        }
    }

    /// <summary>Llave pública en PEM ("-----BEGIN PUBLIC KEY-----"), lista para Firestore.</summary>
    public string ExportPublicKeyPem() => _rsa.ExportSubjectPublicKeyInfoPem();

    /// <summary>
    /// Llave privada en PKCS#8. ¡Bytes sensibles! El llamador debe limpiarlos con
    /// <see cref="CryptographicOperations.ZeroMemory"/> en cuanto termine.
    /// </summary>
    public byte[] ExportPkcs8() => _rsa.ExportPkcs8PrivateKey();

    internal RSA Rsa => _rsa;

    public void Dispose() => _rsa.Dispose();
}
