using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Organizations;

namespace YesOrYesVault.Desktop.Features.Organizations.Settings;

/// <summary>
/// Ajustes de la organización (solo admins): renombrar y, solo para quien la creó, eliminarla
/// con todo lo que contiene.
/// </summary>
public partial class OrganizationSettingsViewModel : ViewModelBase
{
    private readonly OrganizationService _organizations;
    private readonly VaultSession _session;
    private readonly Action<OrgSummary> _onRenamed;
    private readonly Action<string> _onDeleted;
    private OrgSummary _org;

    public OrganizationSettingsViewModel(
        OrganizationService organizations, VaultSession session, OrgSummary org,
        Action<OrgSummary> onRenamed, Action<string> onDeleted)
    {
        _organizations = organizations;
        _session = session;
        _org = org;
        _onRenamed = onRenamed;
        _onDeleted = onDeleted;

        OrgName = org.Name;
        EditableName = org.Name;
        DeleteConfirmation = "";
        CanDelete = org.IsCreatedBy(session.Uid);
    }

    // ─── Nombre ──────────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial string OrgName { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveNameCommand))]
    public partial string EditableName { get; set; }

    private bool CanSaveName() =>
        !string.IsNullOrWhiteSpace(EditableName) && EditableName.Trim().Length <= 80 && EditableName.Trim() != OrgName;

    [RelayCommand(CanExecute = nameof(CanSaveName))]
    private Task SaveNameAsync() => RunAsync(async () =>
    {
        _org = await _organizations.RenameOrganizationAsync(_session, _org, EditableName);
        OrgName = _org.Name;
        EditableName = _org.Name;
        _onRenamed(_org);
        InfoMessage = "Nombre actualizado.";
    }, busyMessage: "Guardando el nombre…");

    // ─── Eliminar ────────────────────────────────────────────────────────────

    /// <summary>Solo quien creó la organización ve la zona de peligro.</summary>
    public bool CanDelete { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial string DeleteConfirmation { get; set; }

    /// <summary>Para confirmar hay que escribir el nombre exacto de la organización.</summary>
    private bool CanConfirmDelete() => CanDelete && DeleteConfirmation.Trim() == OrgName;

    [RelayCommand(CanExecute = nameof(CanConfirmDelete))]
    private Task DeleteAsync() => RunAsync(async () =>
    {
        await _organizations.DeleteOrganizationAsync(_session, _org);
        _onDeleted(_org.Name);
    }, busyMessage: "Eliminando la organización, sus bóvedas y sus miembros…");
}
