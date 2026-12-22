using YesOrYesVault.Core.Backup;
using YesOrYesVault.Core.Vault;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Organizations;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Infrastructure.Backup;

/// <summary>Resultado de una exportación: el archivo y un resumen para mostrar.</summary>
public sealed record BackupExportResult(byte[] File, int VaultCount, int CredentialCount, int SkippedVaults);

/// <summary>Cómo se puede abrir un respaldo con la sesión actual (los 3 casos del visor).</summary>
public enum BackupUnlockMode
{
    /// <summary>Tiene un sobre para esta cuenta: se abre directo.</summary>
    Account,

    /// <summary>No tiene sobre para esta cuenta, pero sí contraseña.</summary>
    Password,

    /// <summary>Ni sobre para esta cuenta ni contraseña: no se puede abrir.</summary>
    None
}

/// <summary>
/// Exporta bóvedas a archivos <c>.yoyv</c>, los abre y restaura credenciales sueltas. Nunca
/// importa en bloque: lo que se restaura siempre se crea como credencial nueva.
/// </summary>
public sealed class BackupService
{
    /// <summary>
    /// Fuerza mínima de la contraseña de un respaldo (escala de <c>PasswordStrength</c>):
    /// 4 = "Muy fuerte". Un archivo se puede atacar sin conexión y sin límite de intentos.
    /// </summary>
    public const int MinimumPasswordScore = 4;

    private readonly VaultService _vaults;
    private readonly OrganizationService _organizations;

    public BackupService(VaultService vaults, OrganizationService organizations)
    {
        _vaults = vaults;
        _organizations = organizations;
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Exportar
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>Respaldo de la bóveda personal. Solo la cuenta actual lo abre sin contraseña.</summary>
    public async Task<BackupExportResult> ExportPersonalAsync(
        VaultSession session, string? password, CancellationToken ct = default)
    {
        using var vault = await _vaults.OpenPersonalVaultAsync(session, ct);
        var backupVault = await ReadVaultAsync(vault, ct);

        var content = new BackupContent(null, [backupVault]);
        var recipients = new[] { new BackupRecipient(session.Uid, session.Keys.ExportPublicKeyPem()) };

        byte[] file = await Task.Run(() => BackupFile.Create(
            content, new BackupScope(BackupScopes.Personal), session.Uid, recipients, password), ct);

        return new BackupExportResult(file, 1, backupVault.Credentials.Count, 0);
    }

    /// <summary>
    /// Respaldo de las bóvedas compartidas de una organización (solo admins). Entran las bóvedas
    /// de las que quien exporta es miembro: las demás no las puede descifrar. Lo abren sin
    /// contraseña todos los administradores activos al momento de exportar.
    /// </summary>
    public async Task<BackupExportResult> ExportOrganizationAsync(
        VaultSession admin, OrgSummary org, string? password, CancellationToken ct = default)
    {
        if (!org.IsAdmin)
            throw new AccountException("Solo los administradores pueden exportar las bóvedas de la organización.");

        var summaries = await _vaults.ListSharedVaultsAsync(admin, org.Id, ct);
        var vaults = new List<BackupVault>();
        int skipped = 0;

        foreach (var summary in summaries)
        {
            try
            {
                using var vault = await _vaults.OpenSharedVaultAsync(admin, org.Id, summary.Id, ct);
                vaults.Add(await ReadVaultAsync(vault, ct));
            }
            catch (Exception e) when (e is AccountException or InvalidDataException or System.Security.Cryptography.CryptographicException)
            {
                skipped++; // ilegible o sin sobre para esta cuenta
            }
        }

        if (vaults.Count == 0)
            throw new AccountException("No hay bóvedas de esta organización que se puedan exportar con esta cuenta.");

        var members = await _organizations.ListMembersAsync(org.Id, ct);
        var recipients = members
            .Where(m => m.Activo && m.IsAdmin && !string.IsNullOrEmpty(m.PublicKeyPem))
            .Select(m => new BackupRecipient(m.Uid, m.PublicKeyPem))
            .ToList();

        // Quien exporta siempre puede abrirlo, aunque su copia de la llave en la org falte
        if (recipients.All(r => r.Uid != admin.Uid))
            recipients.Add(new BackupRecipient(admin.Uid, admin.Keys.ExportPublicKeyPem()));

        var content = new BackupContent(new BackupOrganization(org.Id, org.Name), vaults);
        byte[] file = await Task.Run(() => BackupFile.Create(
            content, new BackupScope(BackupScopes.Organization, org.Id), admin.Uid, recipients, password), ct);

        return new BackupExportResult(file, vaults.Count, vaults.Sum(v => v.Credentials.Count), skipped);
    }

    private static async Task<BackupVault> ReadVaultAsync(OpenedVault vault, CancellationToken ct)
    {
        var categories = await vault.GetCategoriesAsync(ct);
        var credentials = await vault.GetCredentialsAsync(ct);
        return BackupMapper.ToBackup(vault.Id, vault.Name, categories, credentials);
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Abrir
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>Lee la firma y el encabezado. No descifra nada.</summary>
    public BackupPackage Read(byte[] file) => BackupFile.Read(file);

    public BackupUnlockMode GetUnlockMode(BackupPackage package, VaultSession session) =>
        package.HasAccountFor(session.Uid) ? BackupUnlockMode.Account
        : package.HasPassword ? BackupUnlockMode.Password
        : BackupUnlockMode.None;

    public Task<BackupContent> OpenWithAccountAsync(BackupPackage package, VaultSession session) =>
        Task.Run(() => package.OpenWithAccount(session.Uid, session.Keys));

    /// <summary>Argon2id pesado: tarda unos segundos.</summary>
    public Task<BackupContent> OpenWithPasswordAsync(BackupPackage package, string password) =>
        Task.Run(() => package.OpenWithPassword(password));

    // ═════════════════════════════════════════════════════════════════════════
    // Restaurar
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Crea en <paramref name="target"/> una credencial nueva por cada una de <paramref name="items"/>,
    /// con su historial. Las categorías se buscan por nombre en la bóveda destino y las que falten
    /// se crean. Nunca se escribe encima de una credencial existente.
    /// </summary>
    /// <returns>Las credenciales creadas.</returns>
    public async Task<IReadOnlyList<VaultCredential>> RestoreAsync(
        OpenedVault target, BackupVault source, IEnumerable<BackupCredential> items, CancellationToken ct = default)
    {
        var selected = items.ToList();
        if (selected.Count == 0) return [];

        var targetCategories = (await target.GetCategoriesAsync(ct)).ToList();
        var categoryMap = new Dictionary<string, string>();

        // Se crean solo las categorías que usan las credenciales elegidas (también en su historial)
        var neededIds = selected
            .SelectMany(c => c.History.Select(v => v.CategoryId).Prepend(c.CategoryId))
            .OfType<string>()
            .ToHashSet();

        foreach (var category in source.Categories.Where(c => neededIds.Contains(c.Id)))
        {
            var existing = targetCategories.FirstOrDefault(c =>
                string.Equals(c.Name.Trim(), category.Name.Trim(), StringComparison.CurrentCultureIgnoreCase));

            if (existing is null)
            {
                existing = await target.CreateCategoryAsync(category.Name, ct);
                targetCategories.Add(existing);
            }

            categoryMap[category.Id] = existing.Id;
        }

        var restored = new List<VaultCredential>();
        foreach (var credential in selected)
        {
            string? categoryId = credential.CategoryId is { } id && categoryMap.TryGetValue(id, out var mapped) ? mapped : null;
            var data = BackupMapper.ToCredentialData(credential, categoryMap);
            restored.Add(await target.RestoreCredentialAsync(categoryId, data, ct));
        }

        return restored;
    }
}
