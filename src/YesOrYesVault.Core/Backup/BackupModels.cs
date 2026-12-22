using System.Text.Json.Serialization;

namespace YesOrYesVault.Core.Backup;

/// <summary>Valores de <see cref="BackupScope.Type"/>.</summary>
public static class BackupScopes
{
    public const string Personal = "personal";
    public const string Organization = "organizacion";
}

/// <summary>Valores de <see cref="BackupProtection.Type"/>.</summary>
public static class BackupProtectionTypes
{
    /// <summary>La clave del archivo va en un sobre RSA-OAEP con la llave pública de una cuenta.</summary>
    public const string Account = "cuenta";

    /// <summary>La clave del archivo va cifrada con una llave derivada de una contraseña (Argon2id).</summary>
    public const string Password = "contrasena";
}

// ═════════════════════════════════════════════════════════════════════════════
// Encabezado: visible en el archivo y protegido como associated data de AES-GCM
// (si alguien lo modifica, el contenido ya no se descifra). Sin datos sensibles.
// ═════════════════════════════════════════════════════════════════════════════

public sealed record BackupHeader(
    [property: JsonPropertyName("formato")] string Format,
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("creado")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("alcance")] BackupScope Scope,
    [property: JsonPropertyName("exportadoPor")] string ExportedBy,
    [property: JsonPropertyName("contenido")] BackupContentInfo Content,
    [property: JsonPropertyName("protecciones")] IReadOnlyList<BackupProtection> Protections);

/// <param name="Type"><see cref="BackupScopes"/>.</param>
/// <param name="OrgId">Solo en respaldos de organización. El nombre va cifrado en el contenido.</param>
public sealed record BackupScope(
    [property: JsonPropertyName("tipo")] string Type,
    [property: JsonPropertyName("orgId")] string? OrgId = null);

public sealed record BackupContentInfo(
    [property: JsonPropertyName("alg")] string Algorithm);

/// <summary>
/// Una forma de sacar la clave del archivo. Las de tipo cuenta llevan <see cref="Uid"/> y el sobre;
/// la de contraseña lleva los parámetros de Argon2id, el salt y la clave cifrada con su nonce.
/// </summary>
public sealed record BackupProtection(
    [property: JsonPropertyName("tipo")] string Type,
    [property: JsonPropertyName("uid")] string? Uid = null,
    [property: JsonPropertyName("alg")] string? Algorithm = null,
    [property: JsonPropertyName("kdf")] string? Kdf = null,
    [property: JsonPropertyName("memoriaKiB")] int? MemoryKiB = null,
    [property: JsonPropertyName("iteraciones")] int? Iterations = null,
    [property: JsonPropertyName("paralelismo")] int? Parallelism = null,
    [property: JsonPropertyName("salt")] string? Salt = null,
    [property: JsonPropertyName("nonce")] string? Nonce = null,
    [property: JsonPropertyName("claveEnvuelta")] string WrappedKey = "");

// ═════════════════════════════════════════════════════════════════════════════
// Contenido: va cifrado con la clave del archivo. Es el mismo con cualquier protección.
// ═════════════════════════════════════════════════════════════════════════════

/// <param name="Organization">Solo en respaldos de organización.</param>
public sealed record BackupContent(
    [property: JsonPropertyName("organizacion")] BackupOrganization? Organization,
    [property: JsonPropertyName("bovedas")] IReadOnlyList<BackupVault> Vaults);

public sealed record BackupOrganization(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("nombre")] string Name);

/// <param name="Id">El mismo id de la bóveda en Firestore ("personal" para la personal).</param>
public sealed record BackupVault(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("nombre")] string Name,
    [property: JsonPropertyName("categorias")] IReadOnlyList<BackupCategory> Categories,
    [property: JsonPropertyName("credenciales")] IReadOnlyList<BackupCredential> Credentials);

public sealed record BackupCategory(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("nombre")] string Name);

/// <param name="Id">El mismo id del documento en Firestore: con él se compara contra la bóveda actual.</param>
/// <param name="History">Versiones anteriores, de la más reciente a la más vieja.</param>
public sealed record BackupCredential(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("nombre")] string Title,
    [property: JsonPropertyName("usuario")] string Username,
    [property: JsonPropertyName("contrasena")] string Password,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("notas")] string Notes,
    [property: JsonPropertyName("categoria")] string? CategoryId,
    [property: JsonPropertyName("modificada")] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("historial")] IReadOnlyList<BackupVersion> History);

/// <param name="SavedAt">Cuándo se guardó esa versión (su "última modificación" de entonces).</param>
public sealed record BackupVersion(
    [property: JsonPropertyName("nombre")] string Title,
    [property: JsonPropertyName("usuario")] string Username,
    [property: JsonPropertyName("contrasena")] string Password,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("notas")] string Notes,
    [property: JsonPropertyName("categoria")] string? CategoryId,
    [property: JsonPropertyName("guardada")] DateTimeOffset SavedAt);

/// <summary>Cuenta que podrá abrir el respaldo: su UID y su llave pública.</summary>
public sealed record BackupRecipient(string Uid, string PublicKeyPem);
