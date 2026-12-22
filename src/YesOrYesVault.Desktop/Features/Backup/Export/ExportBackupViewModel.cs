using System.Text;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Core.Backup;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Backup;
using YesOrYesVault.Infrastructure.Organizations;

namespace YesOrYesVault.Desktop.Features.Backup.Export;

/// <summary>
/// Diálogo para exportar credenciales a un archivo <c>.yoyv</c>: qué se exporta (la bóveda personal
/// o las bóvedas de una organización, esto último solo para admins) y, opcionalmente, una contraseña
/// para poder abrirlo sin la cuenta. La protección por cuenta va siempre.
/// </summary>
public partial class ExportBackupViewModel : ViewModelBase
{
    private static readonly IBrush EmptySegment = new SolidColorBrush(Color.Parse("#2E2840"));
    private static readonly IBrush WeakBrush = new SolidColorBrush(Color.Parse("#E0656B"));
    private static readonly IBrush FairBrush = new SolidColorBrush(Color.Parse("#E8B65E"));
    private static readonly IBrush StrongBrush = new SolidColorBrush(Color.Parse("#4FB3AC"));
    private static readonly IBrush UnbreakableBrush = new SolidColorBrush(Color.Parse("#D65A8B"));

    private readonly BackupService _backups;
    private readonly FileDialogService _files;
    private readonly VaultSession _session;
    private readonly Action _onClose;

    /// <param name="preselectedOrgId">Organización elegida al abrir (desde sus ajustes); null = la bóveda personal.</param>
    public ExportBackupViewModel(
        BackupService backups, FileDialogService files, VaultSession session,
        IReadOnlyList<OrgSummary> organizations, string? preselectedOrgId, Action onClose)
    {
        _backups = backups;
        _files = files;
        _session = session;
        _onClose = onClose;
        Password = "";
        ConfirmPassword = "";

        // Solo las organizaciones donde se es admin: las demás no se pueden exportar
        AdminOrganizations = organizations.Where(o => o.IsAdmin).ToList();
        SelectedOrganization = AdminOrganizations.FirstOrDefault(o => o.Id == preselectedOrgId)
                               ?? AdminOrganizations.FirstOrDefault();
        IsOrganizationScope = preselectedOrgId is not null && SelectedOrganization?.Id == preselectedOrgId;
    }

    // ─── Qué exportar: dos tarjetas (radio) y un desplegable de organizaciones ──

    public IReadOnlyList<OrgSummary> AdminOrganizations { get; }

    public bool HasAdminOrganizations => AdminOrganizations.Count > 0;

    public string OrganizationDetail => HasAdminOrganizations
        ? "Las bóvedas compartidas a las que tienes acceso"
        : "No eres administrador en ninguna organización";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPersonalScope), nameof(ScopeHint))]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial bool IsOrganizationScope { get; set; }

    /// <summary>Contraparte del radio de organización (para enlazar el radio de "Mi bóveda").</summary>
    public bool IsPersonalScope
    {
        get => !IsOrganizationScope;
        set => IsOrganizationScope = !value;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial OrgSummary? SelectedOrganization { get; set; }

    /// <summary>Quién podrá abrirlo sin contraseña, según lo elegido.</summary>
    public string ScopeHint => IsOrganizationScope
        ? "Sin contraseña, podrán abrirlo los administradores actuales de la organización."
        : "Sin contraseña, solo tu cuenta podrá abrirlo.";

    // ─── Contraseña opcional ─────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial bool UsePassword { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    [NotifyPropertyChangedFor(nameof(Strength), nameof(HasStrength), nameof(StrengthText), nameof(StrengthBrush),
        nameof(StrengthSegments), nameof(IsStrongEnough), nameof(IsTooWeak), nameof(IsConfirmMismatch))]
    public partial string Password { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    [NotifyPropertyChangedFor(nameof(IsConfirmMismatch))]
    public partial string ConfirmPassword { get; set; }

    [ObservableProperty]
    public partial bool IsPasswordVisible { get; set; }

    [RelayCommand]
    private void TogglePasswordVisibility() => IsPasswordVisible = !IsPasswordVisible;

    public PasswordStrengthResult Strength => PasswordStrength.Evaluate(Password);

    public bool HasStrength => Strength.Score > 0;

    public string StrengthText => HasStrength ? $"{Strength.Label} · {Strength.Detail}" : "";

    public IBrush StrengthBrush => Strength.Score switch
    {
        1 => WeakBrush,
        2 => FairBrush,
        6 => UnbreakableBrush,
        _ => StrongBrush
    };

    public IReadOnlyList<IBrush> StrengthSegments =>
        Enumerable.Range(1, 6).Select(i => i <= Strength.Score ? StrengthBrush : EmptySegment).ToList();

    public bool IsStrongEnough => Strength.Score >= BackupService.MinimumPasswordScore;

    /// <summary>Solo se marca cuando ya se escribió algo.</summary>
    public bool IsTooWeak => Password.Length > 0 && !IsStrongEnough;

    public string MinimumText => "Mínimo “Muy fuerte”: unos 25 caracteres mezclados o una frase larga.";

    public bool IsConfirmMismatch => ConfirmPassword.Length > 0 && ConfirmPassword != Password;

    // ─── Exportar ────────────────────────────────────────────────────────────

    private bool CanExport() =>
        (!IsOrganizationScope || SelectedOrganization is not null)
        && (!UsePassword || (IsStrongEnough && Password == ConfirmPassword));

    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportAsync() => RunAsync(async () =>
    {
        var org = IsOrganizationScope ? SelectedOrganization : null;
        string? password = UsePassword ? Password : null;
        if (password is not null)
            InfoMessage = "Leyendo y cifrando… con contraseña tarda unos segundos.";

        var result = org is not null
            ? await _backups.ExportOrganizationAsync(_session, org, password)
            : await _backups.ExportPersonalAsync(_session, password);

        string? fileName = await _files.SaveBackupAsync(SuggestedFileName(org), result.File);
        if (fileName is null)
        {
            InfoMessage = "No se guardó el respaldo.";
            return;
        }

        Password = ConfirmPassword = "";
        string credentials = result.CredentialCount == 1 ? "1 credencial" : $"{result.CredentialCount} credenciales";
        string vaults = result.VaultCount == 1 ? "1 bóveda" : $"{result.VaultCount} bóvedas";
        DoneText = $"Se guardó “{fileName}” con {credentials} de {vaults}.";
        if (result.SkippedVaults > 0)
            DoneText += $" {result.SkippedVaults} bóveda(s) no se pudieron leer y quedaron fuera.";
        IsDone = true;
    }, busyMessage: "Leyendo y cifrando las credenciales…");

    private static string SuggestedFileName(OrgSummary? org)
    {
        string what = org is not null ? Slug(org.Name) : "mi-boveda";
        return $"YesOrYesVault-{what}-{DateTime.Now:yyyy-MM-dd}{BackupFile.Extension}";
    }

    /// <summary>"Equipo de Ciberseguridad" → "equipo-de-ciberseguridad" (sin acentos ni símbolos).</summary>
    private static string Slug(string text)
    {
        var builder = new StringBuilder();
        foreach (char c in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c) && c < 128) builder.Append(char.ToLowerInvariant(c));
            else if ((c == ' ' || c == '-' || c == '_') && builder.Length > 0 && builder[^1] != '-') builder.Append('-');
        }

        string slug = builder.ToString().Trim('-');
        return slug.Length == 0 ? "organizacion" : slug;
    }

    // ─── Terminado ───────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsForm))]
    public partial bool IsDone { get; set; }

    public bool IsForm => !IsDone;

    [ObservableProperty]
    public partial string? DoneText { get; set; }

    /// <summary>No se cierra mientras se cifra.</summary>
    public bool CanClose => !IsBusy;

    [RelayCommand]
    private void Close()
    {
        if (!CanClose) return;
        Password = ConfirmPassword = "";
        _onClose();
    }
}
