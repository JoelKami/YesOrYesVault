using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Features.Admin.Users;
using YesOrYesVault.Desktop.Features.Vault.CreateShared;
using YesOrYesVault.Desktop.Features.Vault.Items;
using YesOrYesVault.Desktop.Features.Vault.Members;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Workspace;

/// <summary>
/// Pantalla principal tras desbloquear: barra lateral (bóveda personal, bóvedas compartidas
/// donde se es miembro y, para admins, administración) y a la derecha la página actual.
/// Solo hay una bóveda abierta (con su clave en memoria) a la vez.
/// </summary>
public partial class VaultWorkspaceViewModel : ViewModelBase
{
    private readonly AccountService _account;
    private readonly VaultService _vaults;
    private readonly CompanyDirectory _directory;
    private readonly ClipboardService _clipboard;
    private readonly DialogService _dialogs;
    private readonly INavigator _nav;
    private readonly VaultSession _session;
    private bool _suppressSelection;

    public VaultWorkspaceViewModel(
        AccountService account, VaultService vaults, CompanyDirectory directory,
        ClipboardService clipboard, DialogService dialogs, INavigator nav, VaultSession session)
    {
        _account = account;
        _vaults = vaults;
        _directory = directory;
        _clipboard = clipboard;
        _dialogs = dialogs;
        _nav = nav;
        _session = session;

        _ = RunAsync(async () =>
        {
            await RefreshSharedVaultsCoreAsync();
            await OpenPersonalCoreAsync();
        }, busyMessage: "Abriendo la bóveda…");
    }

    public string Greeting => _session.NombreCompleto;

    public string Details => $"{(_session.IsAdmin ? "Administrador" : "Miembro")} · {_session.Domain}";

    public bool IsAdmin => _session.IsAdmin;

    public ObservableCollection<SharedVaultSummary> SharedVaults { get; } = [];

    public bool HasNoSharedVaults => SharedVaults.Count == 0;

    [ObservableProperty]
    public partial SharedVaultSummary? SelectedSharedVault { get; set; }

    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    partial void OnSelectedSharedVaultChanged(SharedVaultSummary? value)
    {
        if (!_suppressSelection && value is not null)
            _ = RunAsync(() => OpenSharedCoreAsync(value), busyMessage: "Abriendo la bóveda…");
    }

    // ─── Comandos de la barra lateral ────────────────────────────────────────

    [RelayCommand]
    private Task OpenPersonal() => RunAsync(OpenPersonalCoreAsync, busyMessage: "Abriendo la bóveda…");

    [RelayCommand]
    private Task RefreshSharedVaults() => RunAsync(RefreshSharedVaultsCoreAsync);

    [RelayCommand]
    private void NewSharedVault()
    {
        ClosePage();
        Select(null);
        CurrentPage = new CreateSharedVaultViewModel(
            _vaults, _session,
            onCreated: created => _ = RunAsync(async () =>
            {
                await RefreshSharedVaultsCoreAsync();
                var summary = SharedVaults.FirstOrDefault(v => v.Id == created.Id) ?? created;
                Select(summary);
                await OpenSharedCoreAsync(summary);
            }),
            onCancel: () => _ = RunAsync(OpenPersonalCoreAsync));
    }

    [RelayCommand]
    private void ManageUsers()
    {
        ClosePage();
        Select(null);
        var page = new CompanyUsersViewModel(_directory, _session);
        CurrentPage = page;
        _ = page.LoadAsync();
    }

    [RelayCommand]
    private void SignOut()
    {
        ClosePage();
        _account.SignOut(_session);
        _nav.GoToLogin("Sesión cerrada. Las llaves se borraron de la memoria.");
    }

    // ─── Navegación interna ──────────────────────────────────────────────────

    private async Task OpenPersonalCoreAsync()
    {
        ClosePage();
        Select(null);
        var vault = await _vaults.OpenPersonalVaultAsync(_session);
        var page = new VaultItemsViewModel(vault, _clipboard, _dialogs);
        CurrentPage = page;
        await page.LoadAsync();
    }

    private async Task OpenSharedCoreAsync(SharedVaultSummary summary)
    {
        ClosePage();
        var vault = await _vaults.OpenSharedVaultAsync(_session, summary.Id);
        Action? manageMembers = IsAdmin ? () => ShowMembers(summary.Id, vault.Name) : null;
        var page = new VaultItemsViewModel(vault, _clipboard, _dialogs, manageMembers);
        CurrentPage = page;
        await page.LoadAsync();
    }

    private void ShowMembers(string vaultId, string vaultName)
    {
        // La bóveda se cierra: si se quita a alguien, la clave rota y la abierta quedaría vieja
        ClosePage();
        var page = new VaultMembersViewModel(
            _vaults, _directory, _session, vaultId, vaultName,
            onBack: () => _ = RunAsync(async () =>
            {
                await RefreshSharedVaultsCoreAsync();
                var summary = SharedVaults.FirstOrDefault(v => v.Id == vaultId);
                if (summary is not null)
                {
                    Select(summary);
                    await OpenSharedCoreAsync(summary);
                }
                else
                {
                    await OpenPersonalCoreAsync();
                }
            }, busyMessage: "Abriendo la bóveda…"));
        CurrentPage = page;
        _ = page.LoadAsync();
    }

    private async Task RefreshSharedVaultsCoreAsync()
    {
        string? selectedId = SelectedSharedVault?.Id;
        var vaults = await _vaults.ListSharedVaultsAsync(_session);

        SharedVaults.Clear();
        foreach (var vault in vaults) SharedVaults.Add(vault);

        Select(SharedVaults.FirstOrDefault(v => v.Id == selectedId));
        OnPropertyChanged(nameof(HasNoSharedVaults));
    }

    /// <summary>Cambia la selección de la barra lateral sin abrir la bóveda.</summary>
    private void Select(SharedVaultSummary? summary)
    {
        _suppressSelection = true;
        SelectedSharedVault = summary;
        _suppressSelection = false;
    }

    /// <summary>Cierra la página actual; si es una bóveda, su clave se borra de la memoria.</summary>
    private void ClosePage()
    {
        (CurrentPage as IDisposable)?.Dispose();
        CurrentPage = null;
    }
}
