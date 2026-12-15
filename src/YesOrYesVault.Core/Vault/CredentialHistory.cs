namespace YesOrYesVault.Core.Vault;

/// <summary>
/// Historial de versiones de una credencial (al estilo de KeePass): cada vez que se guarda un cambio,
/// la versión anterior completa se agrega al inicio del historial, que se recorta a
/// <see cref="MaxVersions"/>. Todo vive dentro del mismo blob cifrado de la credencial.
/// </summary>
public static class CredentialHistory
{
    public const int MaxVersions = 10;

    /// <summary>
    /// Arma lo que se va a guardar: los datos nuevos con el historial de la versión anterior y,
    /// si algo cambió, la versión anterior agregada al inicio. Si nada cambió, el historial queda igual.
    /// </summary>
    /// <param name="previous">Credencial tal como está guardada; null si es nueva.</param>
    public static CredentialData Apply(VaultCredential? previous, CredentialData updated, string? updatedCategoryId)
    {
        if (previous is null) return updated with { History = null };

        var history = previous.Data.History ?? [];
        if (!HasChanges(previous.Data, previous.CategoryId, updated, updatedCategoryId))
            return updated with { History = history.Count == 0 ? null : history };

        var snapshot = new CredentialVersion(
            previous.Data.Title, previous.Data.Username, previous.Data.Password,
            previous.Data.Url, previous.Data.Notes, previous.CategoryId, previous.UpdatedAt);

        return updated with { History = [snapshot, .. history.Take(MaxVersions - 1)] };
    }

    public static bool HasChanges(CredentialData a, string? categoryA, CredentialData b, string? categoryB) =>
        !string.Equals(a.Title, b.Title, StringComparison.Ordinal)
        || !string.Equals(a.Username, b.Username, StringComparison.Ordinal)
        || !string.Equals(a.Password, b.Password, StringComparison.Ordinal)
        || !string.Equals(a.Url, b.Url, StringComparison.Ordinal)
        || !string.Equals(a.Notes, b.Notes, StringComparison.Ordinal)
        || !string.Equals(categoryA, categoryB, StringComparison.Ordinal);

    /// <summary>
    /// Qué cambió entre una versión y la que la siguió (para mostrar "Contraseña · Usuario" en la lista).
    /// </summary>
    public static IReadOnlyList<string> ChangedFields(CredentialVersion older, CredentialVersion newer)
    {
        var fields = new List<string>();
        if (older.Password != newer.Password) fields.Add("Contraseña");
        if (older.Username != newer.Username) fields.Add("Usuario");
        if (older.Title != newer.Title) fields.Add("Nombre");
        if (older.Url != newer.Url) fields.Add("Sitio web");
        if (older.Notes != newer.Notes) fields.Add("Notas");
        if (older.CategoryId != newer.CategoryId) fields.Add("Categoría");
        return fields;
    }

    /// <summary>La versión actual expresada como <see cref="CredentialVersion"/>, para comparar.</summary>
    public static CredentialVersion AsVersion(VaultCredential credential) => new(
        credential.Data.Title, credential.Data.Username, credential.Data.Password,
        credential.Data.Url, credential.Data.Notes, credential.CategoryId, credential.UpdatedAt);
}
