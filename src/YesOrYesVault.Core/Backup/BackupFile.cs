using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Konscious.Security.Cryptography;
using YesOrYesVault.Core.Crypto;

namespace YesOrYesVault.Core.Backup;

/// <summary>Error de un respaldo con un mensaje que se puede mostrar tal cual.</summary>
public sealed class BackupException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Archivo de respaldo <c>.yoyv</c>:
/// <code>
/// "YOYV" (4 bytes) · versión (1 byte) · largo del encabezado (4 bytes, little endian)
/// encabezado (JSON UTF-8, visible)
/// nonce del contenido (12 bytes) · contenido cifrado + tag (AES-256-GCM)
/// </code>
/// El contenido se cifra una sola vez con una clave aleatoria del archivo (K) y el encabezado
/// completo como associated data. Las protecciones del encabezado solo guardan K de distintas
/// formas: un sobre RSA-OAEP por cuenta y, opcionalmente, K cifrada con Argon2id(contraseña).
/// Cualquiera de ellas abre exactamente el mismo contenido.
/// </summary>
public static class BackupFile
{
    public const string Extension = ".yoyv";
    public const byte FormatVersion = 1;
    private const string FormatName = "yoyv";
    private const string ContentAlgorithm = "AES-256-GCM";
    private const string EnvelopeAlgorithm = "RSA-OAEP-SHA256";
    private const string PasswordKdf = "argon2id";

    private static readonly byte[] Magic = "YOYV"u8.ToArray();
    private const int PrefixLength = 9; // magic + versión + largo
    private const int MaxHeaderBytes = 1 << 20;
    private const int SaltSizeBytes = 16;

    /// <summary>
    /// Parámetros de Argon2id para la contraseña del archivo: más pesados que los del login porque
    /// un archivo perdido se puede atacar sin límite de intentos. Van en el encabezado, así que se
    /// pueden subir en versiones futuras sin romper los respaldos viejos.
    /// </summary>
    public static KdfParameters PasswordKdfParameters { get; } = new(256 * 1024, 3, 4);

    /// <summary>Contexto con el que se cifra K bajo la contraseña.</summary>
    private const string WrapContext = CryptoConstants.HkdfInfoPrefix + "respaldo/clave";

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    // ═════════════════════════════════════════════════════════════════════════
    // Crear
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Arma el archivo completo. Con contraseña tarda unos segundos (Argon2id pesado): debe
    /// llamarse fuera del hilo de la interfaz.
    /// </summary>
    /// <param name="recipients">Cuentas que podrán abrirlo sin contraseña (al menos una).</param>
    /// <param name="password">Opcional: también se podrá abrir con ella, sin cuenta.</param>
    public static byte[] Create(
        BackupContent content, BackupScope scope, string exportedBy,
        IReadOnlyList<BackupRecipient> recipients, string? password)
    {
        if (recipients.Count == 0)
            throw new ArgumentException("El respaldo necesita al menos una cuenta que lo pueda abrir.", nameof(recipients));

        using var fileKey = SymmetricKey.Generate();

        var protections = recipients
            .DistinctBy(r => r.Uid)
            .Select(r => new BackupProtection(
                BackupProtectionTypes.Account,
                Uid: r.Uid,
                Algorithm: EnvelopeAlgorithm,
                WrappedKey: DigitalEnvelope.Seal(fileKey, r.PublicKeyPem)))
            .ToList();

        if (!string.IsNullOrEmpty(password))
            protections.Add(WrapWithPassword(fileKey, password));

        var header = new BackupHeader(
            FormatName, FormatVersion, DateTimeOffset.UtcNow, scope, exportedBy,
            new BackupContentInfo(ContentAlgorithm), protections);

        byte[] headerBytes = JsonSerializer.SerializeToUtf8Bytes(header, Json);
        if (headerBytes.Length > MaxHeaderBytes)
            throw new BackupException("El respaldo tiene demasiadas cuentas en su encabezado.");

        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(content, Json);
        EncryptedPayload encrypted;
        try
        {
            encrypted = AesGcmCipher.Encrypt(plain, fileKey, Encoding.UTF8.GetString(headerBytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }

        byte[] nonce = Convert.FromBase64String(encrypted.Iv);
        byte[] cipher = Convert.FromBase64String(encrypted.CipherText);

        byte[] file = new byte[PrefixLength + headerBytes.Length + nonce.Length + cipher.Length];
        Magic.CopyTo(file, 0);
        file[4] = FormatVersion;
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(5, 4), headerBytes.Length);
        headerBytes.CopyTo(file, PrefixLength);
        nonce.CopyTo(file, PrefixLength + headerBytes.Length);
        cipher.CopyTo(file, PrefixLength + headerBytes.Length + nonce.Length);
        return file;
    }

    private static BackupProtection WrapWithPassword(SymmetricKey fileKey, string password)
    {
        var parameters = PasswordKdfParameters;
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSizeBytes);

        using var kek = DeriveFromPassword(password, salt, parameters);
        byte[] keyBytes = fileKey.Span.ToArray();
        try
        {
            var wrapped = AesGcmCipher.Encrypt(keyBytes, kek, WrapContext);
            return new BackupProtection(
                BackupProtectionTypes.Password,
                Kdf: PasswordKdf,
                MemoryKiB: parameters.MemoryKiB,
                Iterations: parameters.Iterations,
                Parallelism: parameters.Parallelism,
                Salt: Convert.ToBase64String(salt),
                Nonce: wrapped.Iv,
                WrappedKey: wrapped.CipherText);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyBytes);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Leer
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>Lee la firma y el encabezado (sin descifrar nada).</summary>
    public static BackupPackage Read(byte[] file)
    {
        if (file.Length < PrefixLength || !file.AsSpan(0, 4).SequenceEqual(Magic))
            throw new BackupException("El archivo no es un respaldo de Yes or Yes Vault.");

        if (file[4] != FormatVersion)
            throw new BackupException("Este respaldo es de otra versión de la app. Actualiza Yes or Yes Vault para abrirlo.");

        int headerLength = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(5, 4));
        int minimum = PrefixLength + headerLength + CryptoConstants.GcmNonceSizeBytes + CryptoConstants.GcmTagSizeBytes;
        if (headerLength <= 0 || headerLength > MaxHeaderBytes || minimum > file.Length)
            throw new BackupException("El respaldo está dañado o incompleto.");

        string headerJson = Encoding.UTF8.GetString(file, PrefixLength, headerLength);
        BackupHeader header;
        try
        {
            header = JsonSerializer.Deserialize<BackupHeader>(headerJson, Json)
                     ?? throw new BackupException("El respaldo está dañado o incompleto.");
        }
        catch (JsonException e)
        {
            throw new BackupException("El respaldo está dañado o incompleto.", e);
        }

        int nonceOffset = PrefixLength + headerLength;
        int cipherOffset = nonceOffset + CryptoConstants.GcmNonceSizeBytes;
        var payload = new EncryptedPayload(
            Convert.ToBase64String(file, cipherOffset, file.Length - cipherOffset),
            Convert.ToBase64String(file, nonceOffset, CryptoConstants.GcmNonceSizeBytes));

        return new BackupPackage(header, headerJson, payload);
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Internos compartidos con BackupPackage
    // ═════════════════════════════════════════════════════════════════════════

    internal static SymmetricKey UnwrapWithPassword(BackupProtection protection, string password)
    {
        var parameters = ValidatedParameters(protection);
        byte[] salt;
        try
        {
            salt = Convert.FromBase64String(protection.Salt ?? "");
        }
        catch (FormatException e)
        {
            throw new BackupException("El respaldo está dañado o incompleto.", e);
        }
        if (salt.Length is < 16 or > 64)
            throw new BackupException("El respaldo está dañado o incompleto.");

        using var kek = DeriveFromPassword(password, salt, parameters);
        byte[] keyBytes;
        try
        {
            keyBytes = AesGcmCipher.Decrypt(
                new EncryptedPayload(protection.WrappedKey, protection.Nonce ?? ""), kek, WrapContext);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            throw new BackupException("La contraseña del respaldo es incorrecta.", e);
        }

        try
        {
            return SymmetricKey.FromBytes(keyBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyBytes);
        }
    }

    internal static BackupContent DecryptContent(EncryptedPayload payload, SymmetricKey fileKey, string headerJson)
    {
        byte[] plain;
        try
        {
            plain = AesGcmCipher.Decrypt(payload, fileKey, headerJson);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            throw new BackupException("El respaldo fue modificado o está dañado: no se puede abrir.", e);
        }

        try
        {
            return JsonSerializer.Deserialize<BackupContent>(plain, Json)
                   ?? throw new BackupException("El respaldo está vacío.");
        }
        catch (JsonException e)
        {
            throw new BackupException("El contenido del respaldo no tiene un formato válido.", e);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>
    /// Los parámetros vienen del archivo: se limitan para que uno manipulado no pida, por ejemplo,
    /// 100 GB de memoria y congele el equipo.
    /// </summary>
    private static KdfParameters ValidatedParameters(BackupProtection p)
    {
        if (p.Kdf != PasswordKdf
            || p.MemoryKiB is not (>= 8 * 1024 and <= 2 * 1024 * 1024)
            || p.Iterations is not (>= 1 and <= 20)
            || p.Parallelism is not (>= 1 and <= 16))
        {
            throw new BackupException("El respaldo usa parámetros de contraseña no válidos.");
        }

        return new KdfParameters(p.MemoryKiB.Value, p.Iterations.Value, p.Parallelism.Value);
    }

    private static SymmetricKey DeriveFromPassword(string password, byte[] salt, KdfParameters parameters)
    {
        byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
        byte[]? derived = null;
        try
        {
            using var argon = new Argon2id(passwordBytes)
            {
                Salt = salt,
                MemorySize = parameters.MemoryKiB,
                Iterations = parameters.Iterations,
                DegreeOfParallelism = parameters.Parallelism
            };
            derived = argon.GetBytes(CryptoConstants.AesKeySizeBytes);
            return SymmetricKey.FromBytes(derived);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            if (derived is not null) CryptographicOperations.ZeroMemory(derived);
        }
    }
}

/// <summary>Respaldo leído: encabezado visible y contenido aún cifrado.</summary>
public sealed class BackupPackage
{
    private readonly string _headerJson;
    private readonly EncryptedPayload _payload;

    internal BackupPackage(BackupHeader header, string headerJson, EncryptedPayload payload)
    {
        Header = header;
        _headerJson = headerJson;
        _payload = payload;
    }

    public BackupHeader Header { get; }

    public bool IsOrganization => Header.Scope.Type == BackupScopes.Organization;

    public bool HasPassword => Header.Protections.Any(p => p.Type == BackupProtectionTypes.Password);

    public bool HasAccountFor(string uid) =>
        Header.Protections.Any(p => p.Type == BackupProtectionTypes.Account && p.Uid == uid);

    /// <summary>Abre con el sobre de la cuenta <paramref name="uid"/>.</summary>
    public BackupContent OpenWithAccount(string uid, UserKeyPair keys)
    {
        var protection = Header.Protections.FirstOrDefault(p => p.Type == BackupProtectionTypes.Account && p.Uid == uid)
                         ?? throw new BackupException("Este respaldo no se puede abrir con esta cuenta.");

        SymmetricKey fileKey;
        try
        {
            fileKey = DigitalEnvelope.Open(protection.WrappedKey, keys);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            throw new BackupException("El sobre de esta cuenta en el respaldo no se pudo abrir.", e);
        }

        using (fileKey)
            return BackupFile.DecryptContent(_payload, fileKey, _headerJson);
    }

    /// <summary>Abre con la contraseña. Tarda unos segundos: debe llamarse fuera del hilo de la interfaz.</summary>
    public BackupContent OpenWithPassword(string password)
    {
        var protection = Header.Protections.FirstOrDefault(p => p.Type == BackupProtectionTypes.Password)
                         ?? throw new BackupException("Este respaldo no tiene contraseña.");

        using var fileKey = BackupFile.UnwrapWithPassword(protection, password);
        return BackupFile.DecryptContent(_payload, fileKey, _headerJson);
    }
}
