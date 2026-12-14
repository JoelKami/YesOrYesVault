namespace YesOrYesVault.Core.Vault;

/// <summary>Contenido de una credencial. Se guarda cifrado completo: Firestore no ve ningún campo.</summary>
public sealed record CredentialData(string Title, string Username, string Password, string Url, string Notes);

/// <summary>Contenido de una categoría (cifrado). Se deja como record para poder agregar color/ícono después.</summary>
public sealed record CategoryData(string Name);

/// <summary>Datos de la bóveda (cifrados con su propia clave): por ahora, solo el nombre.</summary>
public sealed record VaultInfoData(string Name);

/// <summary>Categoría ya descifrada.</summary>
public sealed record VaultCategory(string Id, string Name);

/// <summary>Credencial ya descifrada. <see cref="CategoryId"/> null = sin categoría.</summary>
public sealed record VaultCredential(string Id, string? CategoryId, CredentialData Data, DateTimeOffset UpdatedAt);
