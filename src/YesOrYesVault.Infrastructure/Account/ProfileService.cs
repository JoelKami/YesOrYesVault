using YesOrYesVault.Infrastructure.Firestore;

namespace YesOrYesVault.Infrastructure.Account;

/// <summary>Datos del perfil que se muestran en la pantalla de perfil.</summary>
public sealed record UserProfile(string NombreCompleto, string Email, DateTimeOffset? RegisteredAt);

/// <summary>Un equipo con copia de la llave privada (<c>usuarios/{uid}/dispositivos/{id}</c>).</summary>
public sealed record UserDevice(string Id, string Name, DateTimeOffset? RegisteredAt, bool IsCurrent);

/// <summary>
/// Perfil del usuario: leerlo y cambiar el nombre. El nombre vive en <c>usuarios/{uid}</c> y hay
/// una copia en <c>orgs/{orgId}/miembros/{uid}</c> de cada organización (para las listas de
/// miembros), así que al cambiarlo se actualiza todo en el mismo commit.
/// </summary>
public sealed class ProfileService
{
    public const int MaxNameLength = 80;

    private readonly FirestoreClient _db;
    private readonly LocalDeviceStore _localDevices;

    public ProfileService(FirestoreClient db, LocalDeviceStore localDevices)
    {
        _db = db;
        _localDevices = localDevices;
    }

    /// <summary>Una lectura: el documento del perfil.</summary>
    public async Task<UserProfile> GetProfileAsync(VaultSession session, CancellationToken ct = default)
    {
        var doc = await _db.GetAsync(FirestorePaths.Usuario(session.Uid), ct);
        return new UserProfile(
            doc?.GetString("nombre_completo") ?? session.NombreCompleto,
            doc?.GetString("email") ?? session.Email,
            doc?.GetTimestamp("fecha_registro"));
    }

    /// <summary>Cuándo se generó el código de recuperación vigente (una lectura).</summary>
    public async Task<DateTimeOffset?> GetRecoveryCreatedAtAsync(VaultSession session, CancellationToken ct = default)
    {
        var doc = await _db.GetAsync(FirestorePaths.Recuperacion(session.Uid), ct);
        return doc?.GetTimestamp("fecha_creacion");
    }

    /// <summary>Cuántos equipos tienen una copia de la llave privada (una lectura de la colección).</summary>
    public async Task<int> CountDevicesAsync(VaultSession session, CancellationToken ct = default)
    {
        var devices = await _db.ListAsync(DevicesPath(session.Uid), ct);
        return devices.Count;
    }

    /// <summary>Equipos con acceso: este primero y luego del más reciente al más antiguo.</summary>
    public async Task<IReadOnlyList<UserDevice>> ListDevicesAsync(VaultSession session, CancellationToken ct = default)
    {
        string? currentId = _localDevices.Get(session.Uid)?.DeviceId;
        var docs = await _db.ListAsync(DevicesPath(session.Uid), ct);

        return docs
            .Select(d => new UserDevice(
                d.Id,
                string.IsNullOrWhiteSpace(d.GetString("nombre")) ? "Equipo sin nombre" : d.GetString("nombre")!,
                d.GetTimestamp("fecha_registro"),
                d.Id == currentId))
            .OrderByDescending(d => d.IsCurrent)
            .ThenByDescending(d => d.RegisteredAt ?? DateTimeOffset.MinValue)
            .ToList();
    }

    /// <summary>
    /// Quita el acceso de un equipo borrando su copia cifrada de la llave privada. Ese equipo ya no
    /// podrá desbloquear con huella: tendrá que volver a entrar con el código de recuperación.
    /// Este mismo equipo no se puede quitar desde aquí (se perdería el acceso con la sesión abierta).
    /// </summary>
    public async Task RevokeDeviceAsync(VaultSession session, string deviceId, CancellationToken ct = default)
    {
        if (_localDevices.Get(session.Uid)?.DeviceId == deviceId)
            throw new AccountException("Este equipo no se puede quitar desde aquí.");

        await _db.DeleteAsync(FirestorePaths.Dispositivo(session.Uid, deviceId), ct);
    }

    private static string DevicesPath(string uid) => $"{FirestorePaths.Usuario(uid)}/dispositivos";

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
