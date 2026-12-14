using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace YesOrYesVault.Core.Crypto;

/// <summary>Parámetros de Argon2id. Se guardan con la versión del esquema para poder subirlos en el futuro.</summary>
public sealed record KdfParameters(int MemoryKiB, int Iterations, int Parallelism)
{
    /// <summary>64 MiB, 3 iteraciones, 4 hilos (mismos valores por defecto que usa Bitwarden).</summary>
    public static KdfParameters Default { get; } = new(64 * 1024, 3, 4);
}

/// <summary>
/// Lo que sale de la contraseña maestra:
/// <list type="bullet">
/// <item><see cref="AuthKey"/>: se manda a Firebase Auth en lugar de la contraseña real.</item>
/// <item><see cref="EncryptionKey"/>: nunca sale del equipo; es un ingrediente de la KEK.</item>
/// </list>
/// </summary>
public sealed class MasterKeys : IDisposable
{
    internal MasterKeys(string authKey, SymmetricKey encryptionKey)
    {
        AuthKey = authKey;
        EncryptionKey = encryptionKey;
    }

    public string AuthKey { get; }
    public SymmetricKey EncryptionKey { get; }

    public void Dispose() => EncryptionKey.Dispose();
}

public static class MasterKeyDerivation
{
    /// <summary>Argon2id es lento a propósito: corre en un hilo aparte para no congelar la UI.</summary>
    public static Task<MasterKeys> DeriveAsync(
        string password, string email, KdfParameters? parameters = null, CancellationToken ct = default) =>
        Task.Run(() => Derive(password, email, parameters), ct);

    public static MasterKeys Derive(string password, string email, KdfParameters? parameters = null)
    {
        parameters ??= KdfParameters.Default;

        byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
        byte[]? master = null;
        byte[]? auth = null;
        byte[]? enc = null;
        try
        {
            using (var argon = new Argon2id(passwordBytes))
            {
                argon.Salt = SaltFor(email);
                argon.MemorySize = parameters.MemoryKiB;
                argon.Iterations = parameters.Iterations;
                argon.DegreeOfParallelism = parameters.Parallelism;
                master = argon.GetBytes(32);
            }

            auth = HKDF.Expand(HashAlgorithmName.SHA256, master, 32, Info("master/auth"));
            enc = HKDF.Expand(HashAlgorithmName.SHA256, master, 32, Info("master/enc"));

            return new MasterKeys(Convert.ToBase64String(auth), SymmetricKey.FromBytes(enc));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            if (master is not null) CryptographicOperations.ZeroMemory(master);
            if (auth is not null) CryptographicOperations.ZeroMemory(auth);
            if (enc is not null) CryptographicOperations.ZeroMemory(enc);
        }
    }

    /// <summary>
    /// Salt determinista a partir del correo: así se puede derivar la clave ANTES de iniciar
    /// sesión (todavía no podemos leer Firestore). Es único por usuario, que es lo que importa.
    /// </summary>
    public static byte[] SaltFor(string email) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(CryptoConstants.HkdfInfoPrefix + "salt|" + email.Trim().ToLowerInvariant()));

    private static byte[] Info(string label) => Encoding.UTF8.GetBytes(CryptoConstants.HkdfInfoPrefix + label);
}
