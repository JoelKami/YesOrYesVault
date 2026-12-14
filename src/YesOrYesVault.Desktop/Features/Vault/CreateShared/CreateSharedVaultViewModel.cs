using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.CreateShared;

/// <summary>Creación de una bóveda compartida (solo admins). Nace con el admin como único miembro.</summary>
public partial class CreateSharedVaultViewModel : ViewModelBase
{
    private readonly VaultService _vaults;
    private readonly VaultSession _session;
    private readonly Action<SharedVaultSummary> _onCreated;
    private readonly Action _onCancel;

    public CreateSharedVaultViewModel(
        VaultService vaults, VaultSession session, Action<SharedVaultSummary> onCreated, Action onCancel)
    {
        _vaults = vaults;
        _session = session;
        _onCreated = onCreated;
        _onCancel = onCancel;
        Name = "";
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    public partial string Name { get; set; }

    private bool CanCreate() => !string.IsNullOrWhiteSpace(Name);

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private Task CreateAsync() => RunAsync(async () =>
    {
        var created = await _vaults.CreateSharedVaultAsync(_session, Name);
        _onCreated(created);
    }, busyMessage: "Creando la bóveda…");

    [RelayCommand]
    private void Cancel() => _onCancel();
}
