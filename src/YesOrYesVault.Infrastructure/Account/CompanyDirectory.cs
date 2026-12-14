using YesOrYesVault.Infrastructure.Firestore;

namespace YesOrYesVault.Infrastructure.Account;

/// <summary>Usuario de la empresa tal como está en su perfil de Firestore.</summary>
public sealed record CompanyUser(
    string Uid, string Email, string NombreCompleto, string Rol, bool Activo, string PublicKeyPem)
{
    public bool IsAdmin => Rol == "ADMIN";
}

/// <summary>Lectura y administración de los usuarios de la empresa (activar, desactivar, rol).</summary>
public sealed class CompanyDirectory
{
    private readonly FirestoreClient _db;

    public CompanyDirectory(FirestoreClient db) => _db = db;

    public async Task<IReadOnlyList<CompanyUser>> ListUsersAsync(VaultSession session, CancellationToken ct = default)
    {
        var docs = await _db.ListAsync(FirestorePaths.Usuarios(session.Domain), ct);
        return docs
            .Select(ToUser)
            .OrderBy(u => u.NombreCompleto, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Solo un admin puede hacerlo, y nunca sobre sí mismo (lo exigen las reglas).</summary>
    public Task SetActiveAsync(VaultSession admin, string uid, bool activo, CancellationToken ct = default) =>
        _db.UpdateAsync(FirestorePaths.Usuario(admin.Domain, uid),
            new Dictionary<string, object?> { ["activo"] = activo }, ct);

    public Task SetRoleAsync(VaultSession admin, string uid, string rol, CancellationToken ct = default) =>
        _db.UpdateAsync(FirestorePaths.Usuario(admin.Domain, uid),
            new Dictionary<string, object?> { ["rol"] = rol }, ct);

    internal static CompanyUser ToUser(FirestoreDocument doc) => new(
        doc.Id,
        doc.GetString("email") ?? "",
        doc.GetString("nombre_completo") ?? "",
        doc.GetString("rol") ?? "MEMBER",
        doc.GetBool("activo") == true,
        doc.GetString("public_key") ?? "");
}
