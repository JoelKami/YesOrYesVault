namespace YesOrYesVault.Core.Vault;

/// <summary>
/// Contenido de una credencial. Se guarda cifrado completo: Firestore no ve ningún campo.
/// <see cref="History"/> viaja en el mismo blob cifrado (las versiones anteriores, de la más
/// reciente a la más vieja). Las credenciales guardadas antes de existir el historial lo traen en null.
/// </summary>
public sealed record CredentialData(
    string Title,
    string Username,
    string Password,
    string Url,
    string Notes,
    IReadOnlyList<CredentialVersion>? History = null);

/// <summary>
/// Una versión anterior de la credencial, tal como estaba antes de un cambio.
/// Es plana (sin historial propio) para que el historial no se anide.
/// </summary>
/// <param name="SavedAt">Cuándo se guardó esa versión (su "última modificación" de entonces).</param>
public sealed record CredentialVersion(
    string Title,
    string Username,
    string Password,
    string Url,
    string Notes,
    string? CategoryId,
    DateTimeOffset SavedAt);

/// <summary>Contenido de una categoría (cifrado). Se deja como record para poder agregar color/ícono después.</summary>
public sealed record CategoryData(string Name);

/// <summary>Datos de la bóveda (cifrados con su propia clave): por ahora, solo el nombre.</summary>
public sealed record VaultInfoData(string Name);

/// <summary>Categoría ya descifrada.</summary>
public sealed record VaultCategory(string Id, string Name);

/// <summary>Credencial ya descifrada. <see cref="CategoryId"/> null = sin categoría.</summary>
public sealed record VaultCredential(string Id, string? CategoryId, CredentialData Data, DateTimeOffset UpdatedAt);
