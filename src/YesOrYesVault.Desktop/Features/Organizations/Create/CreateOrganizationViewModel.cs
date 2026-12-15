using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Organizations;

namespace YesOrYesVault.Desktop.Features.Organizations.Create;

/// <summary>Crear una organización: quien la crea queda como admin y se crea su bóveda "General".</summary>
public partial class CreateOrganizationViewModel : ViewModelBase
{
    private readonly OrganizationService _organizations;
    private readonly VaultSession _session;
    private readonly Action<OrgSummary> _onCreated;
    private readonly Action _onCancel;

    public CreateOrganizationViewModel(
        OrganizationService organizations, VaultSession session, Action<OrgSummary> onCreated, Action onCancel)
    {
        _organizations = organizations;
        _session = session;
        _onCreated = onCreated;
        _onCancel = onCancel;
        Name = "";
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    public partial string Name { get; set; }

    private bool CanCreate() => !string.IsNullOrWhiteSpace(Name) && Name.Trim().Length <= 80;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private Task CreateAsync() => RunAsync(async () =>
    {
        var created = await _organizations.CreateOrganizationAsync(_session, Name);
        _onCreated(created);
    }, busyMessage: "Creando la organización…");

    [RelayCommand]
    private void Cancel() => _onCancel();
}
