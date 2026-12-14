using System.Security.Cryptography;

namespace YesOrYesVault.Core.Crypto;

/// <summary>
/// Clave AES-256 en memoria. Equivale al SecretKey de Kotlin, pero al hacer Dispose
/// sobrescribe los bytes con ceros para no dejarlos en la RAM.
/// Úsala siempre con <c>using</c>.
/// </summary>
public sealed class SymmetricKey : IDisposable
{
    private readonly byte[] _key;
    private bool _disposed;

    private SymmetricKey(byte[] key) => _key = key;

    /// <summary>Clave aleatoria nueva (clave de bóveda personal o Clave_Grupo_AES).</summary>
    public static SymmetricKey Generate() =>
        new(RandomNumberGenerator.GetBytes(CryptoConstants.AesKeySizeBytes));

    /// <summary>Copia los bytes recibidos. El llamador sigue siendo dueño de su copia y debe limpiarla.</summary>
    public static SymmetricKey FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != CryptoConstants.AesKeySizeBytes)
            throw new CryptographicException("La clave debe ser AES-256 (32 bytes).");
        return new SymmetricKey(bytes.ToArray());
    }

    internal ReadOnlySpan<byte> Span
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _key;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        CryptographicOperations.ZeroMemory(_key);
        _disposed = true;
    }
}
