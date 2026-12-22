using YesOrYesVault.Core.Vault;

namespace YesOrYesVault.Core.Backup;

/// <summary>Cómo está una credencial del respaldo frente a la bóveda actual.</summary>
public enum BackupItemState
{
    /// <summary>Mismo id y con campos distintos.</summary>
    Changed,

    /// <summary>El id no está, pero hay una con el mismo nombre y sitio web (p. ej. en una base nueva).</summary>
    PossibleMatch,

    /// <summary>Solo existe en el respaldo: se borró después o la bóveda es nueva.</summary>
    OnlyInBackup,

    /// <summary>Solo existe en la bóveda: se creó después del respaldo.</summary>
    OnlyInVault,

    /// <summary>Mismo id y todos los campos iguales.</summary>
    Same
}

/// <param name="ChangedFields">Campos distintos ("Contraseña", "Usuario"…), como en el historial.</param>
/// <param name="BackupPasswordValidUntil">
/// Si la contraseña del respaldo aparece en el historial actual: hasta cuándo estuvo vigente.
/// </param>
public sealed record BackupComparisonItem(
    BackupItemState State,
    BackupCredential? Backup,
    VaultCredential? Current,
    IReadOnlyList<string> ChangedFields,
    DateTimeOffset? BackupPasswordValidUntil);

/// <summary>
/// Compara una bóveda del respaldo con la bóveda actual. Se empareja primero por id (el mismo del
/// documento en Firestore); lo que no aparece por id se intenta emparejar por nombre + sitio web,
/// y eso se marca solo como posible coincidencia.
/// </summary>
public static class BackupComparer
{
    public static IReadOnlyList<BackupComparisonItem> Compare(
        BackupVault backup, IReadOnlyList<VaultCredential> current, IReadOnlyList<VaultCategory> currentCategories)
    {
        var backupCategoryNames = backup.Categories.ToDictionary(c => c.Id, c => c.Name);
        var currentCategoryNames = currentCategories.ToDictionary(c => c.Id, c => c.Name);
        var currentById = current.ToDictionary(c => c.Id);
        var backupIds = backup.Credentials.Select(c => c.Id).ToHashSet();
        var used = new HashSet<string>();
        var items = new List<BackupComparisonItem>();

        foreach (var saved in backup.Credentials)
        {
            if (currentById.TryGetValue(saved.Id, out var now))
            {
                used.Add(now.Id);
                var fields = Differences(saved, now, backupCategoryNames, currentCategoryNames);
                items.Add(new BackupComparisonItem(
                    fields.Count == 0 ? BackupItemState.Same : BackupItemState.Changed,
                    saved, now, fields, PasswordValidUntil(saved, now)));
                continue;
            }

            // Sin id: misma credencial con otro id (base nueva o se volvió a crear a mano)
            var candidate = current.FirstOrDefault(c =>
                !used.Contains(c.Id) && !backupIds.Contains(c.Id)
                && SameText(c.Data.Title, saved.Title) && SameUrl(c.Data.Url, saved.Url));

            if (candidate is not null)
            {
                used.Add(candidate.Id);
                items.Add(new BackupComparisonItem(
                    BackupItemState.PossibleMatch, saved, candidate,
                    Differences(saved, candidate, backupCategoryNames, currentCategoryNames),
                    PasswordValidUntil(saved, candidate)));
            }
            else
            {
                items.Add(new BackupComparisonItem(BackupItemState.OnlyInBackup, saved, null, [], null));
            }
        }

        foreach (var now in current.Where(c => !used.Contains(c.Id)))
            items.Add(new BackupComparisonItem(BackupItemState.OnlyInVault, null, now, [], null));

        return items
            .OrderBy(i => i.State)
            .ThenBy(i => i.Backup?.Title ?? i.Current?.Data.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static List<string> Differences(
        BackupCredential saved, VaultCredential now,
        IReadOnlyDictionary<string, string> backupCategories, IReadOnlyDictionary<string, string> currentCategories)
    {
        var fields = new List<string>();
        if (saved.Password != now.Data.Password) fields.Add("Contraseña");
        if (saved.Username != now.Data.Username) fields.Add("Usuario");
        if (saved.Title != now.Data.Title) fields.Add("Nombre");
        if (saved.Url != now.Data.Url) fields.Add("Sitio web");
        if (saved.Notes != now.Data.Notes) fields.Add("Notas");

        // Las categorías se comparan por nombre: en una base nueva los ids cambian
        string? before = saved.CategoryId is { } a && backupCategories.TryGetValue(a, out var n1) ? n1 : null;
        string? after = now.CategoryId is { } b && currentCategories.TryGetValue(b, out var n2) ? n2 : null;
        if (!SameText(before ?? "", after ?? "")) fields.Add("Categoría");

        return fields;
    }

    /// <summary>
    /// Si la contraseña del respaldo está en el historial actual, devuelve hasta cuándo estuvo vigente:
    /// la fecha de la versión que la reemplazó (el historial va de la más reciente a la más vieja).
    /// </summary>
    private static DateTimeOffset? PasswordValidUntil(BackupCredential saved, VaultCredential now)
    {
        if (saved.Password == now.Data.Password) return null;

        var history = now.Data.History ?? [];
        for (int i = 0; i < history.Count; i++)
        {
            if (history[i].Password == saved.Password)
                return i == 0 ? now.UpdatedAt : history[i - 1].SavedAt;
        }

        return null;
    }

    private static bool SameText(string a, string b) =>
        string.Equals(a.Trim(), b.Trim(), StringComparison.CurrentCultureIgnoreCase);

    /// <summary>Sitios web iguales sin importar mayúsculas, "https://", "www." ni la diagonal final.</summary>
    private static bool SameUrl(string a, string b) => NormalizeUrl(a) == NormalizeUrl(b);

    private static string NormalizeUrl(string url)
    {
        string u = url.Trim().ToLowerInvariant();
        foreach (string prefix in new[] { "https://", "http://" })
            if (u.StartsWith(prefix, StringComparison.Ordinal)) u = u[prefix.Length..];
        if (u.StartsWith("www.", StringComparison.Ordinal)) u = u[4..];
        return u.TrimEnd('/');
    }
}

/// <summary>Conversión entre las credenciales de la bóveda y las del respaldo.</summary>
public static class BackupMapper
{
    public static BackupVault ToBackup(
        string vaultId, string vaultName, IReadOnlyList<VaultCategory> categories, IReadOnlyList<VaultCredential> credentials) =>
        new(
            vaultId,
            vaultName,
            categories.Select(c => new BackupCategory(c.Id, c.Name)).ToList(),
            credentials.Select(ToBackup).ToList());

    public static BackupCredential ToBackup(VaultCredential c) => new(
        c.Id, c.Data.Title, c.Data.Username, c.Data.Password, c.Data.Url, c.Data.Notes, c.CategoryId, c.UpdatedAt,
        (c.Data.History ?? []).Select(v => new BackupVersion(
            v.Title, v.Username, v.Password, v.Url, v.Notes, v.CategoryId, v.SavedAt)).ToList());

    /// <summary>
    /// Datos para volver a crear la credencial en una bóveda, con su historial. Los ids de categoría
    /// se traducen con <paramref name="categoryMap"/> (id del respaldo → id en la bóveda destino).
    /// </summary>
    public static CredentialData ToCredentialData(BackupCredential c, IReadOnlyDictionary<string, string> categoryMap)
    {
        string? Map(string? id) => id is not null && categoryMap.TryGetValue(id, out var mapped) ? mapped : null;

        var history = c.History
            .Select(v => new CredentialVersion(v.Title, v.Username, v.Password, v.Url, v.Notes, Map(v.CategoryId), v.SavedAt))
            .ToList();

        return new CredentialData(c.Title, c.Username, c.Password, c.Url, c.Notes, history.Count == 0 ? null : history);
    }
}
