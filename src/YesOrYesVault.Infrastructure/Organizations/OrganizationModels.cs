namespace YesOrYesVault.Infrastructure.Organizations;

/// <summary>Organización del usuario (para el selector), con su rol en ella y quién la creó.</summary>
public sealed record OrgSummary(string Id, string Name, string Rol, string CreatorUid)
{
    public bool IsAdmin => Rol == OrgRoles.Admin;

    /// <summary>Solo quien creó la organización puede eliminarla, y no se le puede quitar ni degradar.</summary>
    public bool IsCreatedBy(string uid) => CreatorUid == uid;

    public string RoleLabel => IsAdmin ? "Administrador" : "Miembro";
}

public static class OrgRoles
{
    public const string Admin = "ADMIN";
    public const string Member = "MEMBER";
}

/// <summary>Miembro de una organización, con la copia de su llave pública (para sellar sobres).</summary>
public sealed record OrgMember(string Uid, string Email, string NombreCompleto, string Rol, bool Activo, string PublicKeyPem)
{
    public bool IsAdmin => Rol == OrgRoles.Admin;
}

/// <summary>Invitación a una organización. <see cref="Code"/> va con guiones (para mostrar).</summary>
public sealed record OrgInvitation(
    string Code,
    string OrgId,
    string OrgName,
    string? EmailDestino,
    int UsosMax,
    int Usos,
    DateTimeOffset Expira,
    IReadOnlyList<string> VaultIds)
{
    public bool IsExpired => Expira <= DateTimeOffset.UtcNow;

    public bool IsExhausted => Usos >= UsosMax;

    public bool IsUsable => !IsExpired && !IsExhausted;
}

/// <summary>Resultado de quitar a un miembro de la organización.</summary>
/// <param name="RotatedVaults">
/// Bóvedas cuya clave se rotó: las que el admin puede abrir. Las bóvedas donde el admin no es
/// miembro no se pueden rotar desde su sesión; el acceso igual queda bloqueado por las reglas.
/// </param>
public sealed record MemberRemovalResult(int RotatedVaults);
