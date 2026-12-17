using YesOrYesVault.Infrastructure.Firestore;

namespace YesOrYesVault.Infrastructure.Account;

/// <summary>Datos del perfil que se muestran en la pantalla de perfil.</summary>
public sealed record UserProfile(string NombreCompleto, string Email, DateTimeOffset? RegisteredAt);

/// <summary>
/// Perfil del usuario: leerlo y cambiar el nombre. El nombre vive en <c>usuarios/{uid}</c> y hay
/// una copia en <c>orgs/{orgId}/miembros/{uid}</c> de cada organización (para las listas de
/// miembros), así que al cambiarlo se actualiza todo en el mismo commit.
/// </summary>
public sealed class ProfileService
{
    public const int MaxNameLength = 80;

    private readonly FirestoreClient _db;

    public ProfileService(FirestoreClient db) => _db = db;

    /// <summary>Una lectura: el documento del perfil.</summary>
    public async Task<UserProfile> GetProfileAsync(VaultSession session, CancellationToken ct = default)
    {
        var doc = await _db.GetAsync(FirestorePaths.Usuario(session.Uid), ct);
        return new UserProfile(
            doc?.GetString("nombre_completo") ?? session.NombreCompleto,
            doc?.GetString("email") ?? session.Email,
            doc?.GetTimestamp("fecha_registro"));
    }

    /// <summary>Cuántos equipos tienen una copia de la llave privada (una lectura de la colección).</summary>
    public async Task<int> CountDevicesAsync(VaultSession session, CancellationToken ct = default)
    {
        var devices = await _db.ListAsync($"{FirestorePaths.Usuario(session.Uid)}/dispositivos", ct);
        return devices.Count;
    }

    /// <summary>
    /// Cambia el nombre en el perfil y en la membresía de cada organización indicada.
    /// Si algo falla no se cambia nada (un solo commit). Devuelve el nombre ya limpio.
    /// </summary>
    public async Task<string> RenameAsync(
        VaultSession session, string newName, IEnumerable<string> orgIds, CancellationToken ct = default)
    {
        string name = newName.Trim();
        if (name.Length == 0) throw new AccountException("El nombre no puede quedar vacío.");
        if (name.Length > MaxNameLength) throw new AccountException($"El nombre admite hasta {MaxNameLength} caracteres.");

        var fields = new Dictionary<string, object?> { ["nombre_completo"] = name };
        string[] mask = ["nombre_completo"];

        var writes = new List<FirestoreWrite>
        {
            new FirestoreWrite.Set(FirestorePaths.Usuario(session.Uid), fields) { UpdateMask = mask, MustExist = true }
        };
        writes.AddRange(orgIds.Distinct().Select(orgId =>
            new FirestoreWrite.Set(FirestorePaths.Miembro(orgId, session.Uid), fields) { UpdateMask = mask, MustExist = true }));

        await _db.CommitAsync(writes, ct);

        session.NombreCompleto = name;
        return name;
    }
}
