using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Features.Vault.Personal;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Workspace;

/// <summary>
/// Pantalla principal tras desbloquear: barra lateral con las bóvedas y, a la derecha,
/// la bóveda seleccionada. Solo se abre (y descifra) una bóveda a la vez.
/// </summary>
public partial class VaultWorkspaceViewModel : ViewModelBase
{
    private readonly AccountService _account;
    private readonly VaultService _vaults;
    private readonly ClipboardService _clipboard;
    private readonly INavigator _nav;
    private readonly VaultSession _session;

    public VaultWorkspaceViewModel(
        AccountService account, VaultService vaults, ClipboardService clipboard, INavigator nav, VaultSession session)
    {
        _account = account;
        _vaults = vaults;
        _clipboard = clipboard;
        _nav = nav;
        _session = session;

        _ = OpenPersonalAsync();
    }

    public string Greeting => _session.NombreCompleto;

    public string Details => $"{(_session.IsAdmin ? "Administrador" : "Miembro")} · {_session.Domain}";

    [ObservableProperty]
    public partial ViewModelBase? CurrentVault { get; set; }

    [RelayCommand]
    private Task OpenPersonalAsync() => RunAsync(async () =>
    {
        if (CurrentVault is PersonalVaultViewModel) return;

        CloseCurrentVault();
        var vault = await _vaults.OpenPersonalVaultAsync(_session);
        var viewModel = new PersonalVaultViewModel(vault, _clipboard);
        CurrentVault = viewModel;
        await viewModel.LoadAsync();
    }, busyMessage: "Abriendo la bóveda personal…");

    [RelayCommand]
    private void SignOut()
    {
        CloseCurrentVault();
        _account.SignOut(_session);
        _nav.GoToLogin("Sesión cerrada. Las llaves se borraron de la memoria.");
    }

    private void CloseCurrentVault()
    {
        (CurrentVault as IDisposable)?.Dispose();
        CurrentVault = null;
    }
}
