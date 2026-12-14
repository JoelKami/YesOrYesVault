namespace YesOrYesVault.Core.Crypto;

/// <summary>Parámetros criptográficos fijos de la app (versión 1 del esquema).</summary>
public static class CryptoConstants
{
    /// <summary>AES-256: 32 bytes.</summary>
    public const int AesKeySizeBytes = 32;

    /// <summary>IV/nonce de AES-GCM: 12 bytes, nuevo en cada cifrado.</summary>
    public const int GcmNonceSizeBytes = 12;

    /// <summary>Tag de autenticación de AES-GCM: 16 bytes (128 bits).</summary>
    public const int GcmTagSizeBytes = 16;

    /// <summary>Tamaño de las llaves RSA de usuario.</summary>
    public const int RsaKeySizeBits = 3072;

    /// <summary>Tamaño mínimo aceptado al importar la llave pública de otro usuario.</summary>
    public const int RsaMinKeySizeBits = 2048;

    /// <summary>Prefijo de las etiquetas "info" de HKDF, para separar dominios de uso.</summary>
    public const string HkdfInfoPrefix = "YesOrYesVault/v1/";
}
