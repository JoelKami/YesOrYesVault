namespace YesOrYesVault.Core.Abstractions;

/// <summary>
/// Segundo factor ligado al hardware (Windows Hello + TPM en Windows).
/// Core solo conoce esta interfaz; la implementación vive en Infrastructure.
/// </summary>
public interface IHardwareKeyProvider
{
    /// <summary>¿El equipo tiene Windows Hello configurado?</summary>
    Task<bool> IsAvailableAsync();

    /// <summary>¿Ya existe la llave de hardware con este nombre en este equipo?</summary>
    Task<bool> HasKeyAsync(string keyName);

    /// <summary>Crea la llave en el TPM. Pide la huella.</summary>
    Task CreateKeyAsync(string keyName, CancellationToken ct = default);

    /// <summary>
    /// Firma <paramref name="challenge"/> con la llave del TPM (pide la huella) y deriva
    /// el secreto_chip de 32 bytes. Siempre devuelve lo mismo para la misma llave y el mismo reto.
    /// El llamador debe limpiar el resultado al terminar.
    /// </summary>
    Task<byte[]> DeriveSecretAsync(string keyName, byte[] challenge, CancellationToken ct = default);

    /// <summary>Borra la llave del TPM (al revocar este equipo).</summary>
    Task DeleteKeyAsync(string keyName);
}
