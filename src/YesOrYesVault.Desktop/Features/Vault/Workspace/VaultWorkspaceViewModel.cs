using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Features.Backup.Export;
using YesOrYesVault.Desktop.Features.Backup.Viewer;
using YesOrYesVault.Desktop.Features.Organizations.Create;
using YesOrYesVault.Desktop.Features.Organizations.Invitations;
using YesOrYesVault.Desktop.Features.Organizations.Join;
using YesOrYesVault.Desktop.Features.Organizations.Members;
using YesOrYesVault.Desktop.Features.Organizations.Settings;
using YesOrYesVault.Desktop.Features.Organizations.Welcome;
using YesOrYesVault.Desktop.Features.Profile;
using YesOrYesVault.Desktop.Features.Vault.CreateShared;
using YesOrYesVault.Desktop.Features.Vault.Items;
using YesOrYesVault.Desktop.Features.Vault.Members;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Backup;
using YesOrYesVault.Infrastructure.Organizations;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Workspace;

/// <summary>
/// Pantalla principal tras desbloquear. Barra lateral: bóveda personal (siempre la misma),
/// bóvedas compartidas de la organización seleccionada, administración (si se es admin) y,
/// abajo, el selector de organización. A la derecha, la página actual.
/// Solo hay una bóveda abierta (con su clave en memoria) a la vez.
/// </summary>
public partial class VaultWorkspaceViewModel : ViewModelBase, ISessionPage
{
    private readonly AccountService _account;
    private readonly VaultService _vaults;
    private readonly OrganizationService _organizations;
    private readonly ProfileService _profiles;
    private readonly BackupService _backups;
    private readonly ClipboardService _clipboard;
    private readonly DialogService _dialogs;
    private readonly FileDialogService _files;
    private readonly LocalPreferencesStore _preferences;
    private readonly INavigator _nav;
    private readonly VaultSession _session;
    private bool _suppressVaultSelection;
    private bool _suppressOrgSelection;

    public VaultWorkspaceViewModel(
        AccountService account, VaultService vaults, OrganizationService organizations, ProfileService profiles,
        BackupService backups, ClipboardService clipboard, DialogService dialogs, FileDialogService files,
        LocalPreferencesStore preferences,
        INavigator nav, VaultSession session)
    {
        _account = account;
        _vaults = vaults;
        _organizations = organizations;
        _profiles = profiles;
        _backups = backups;
        _clipboard = clipboard;
        _dialogs = dialogs;
        _files = files;
        _preferences = preferences;
        _nav = nav;
        _session = session;

        _ = RunAsync(async () =>
        {
            await LoadOrganizationsAsync(_preferences.GetLastOrgId(_session.Uid));

            if (Organizations.Count == 0) ShowWelcome();
            else await OpenPersonalCoreAsync();
        }, busyMessage: "Abriendo…");
    }

    public string Greeting => _session.NombreCompleto;

    public string Email => _session.Email;

    // ─── Organizaciones ──────────────────────────────────────────────────────

    public ObservableCollection<OrgSummary> Organizations { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOrganization), nameof(IsOrgAdmin), nameof(HasNoSharedVaults))]
    public partial OrgSummary? SelectedOrganization { get; set; }

    public bool HasOrganization => SelectedOrganization is not null;

    public bool HasNoOrganizations => Organizations.Count == 0;

    public bool IsOrgAdmin => SelectedOrganization?.IsAdmin == true;

    partial void OnSelectedOrganizationChanged(OrgSummary? value)
    {
        if (_suppressOrgSelection || value is null) return;

        // Al cambiar de organización se abre su "General" (o la primera bóveda); sin ninguna, la personal
        _ = RunAsync(async () =>
        {
            await LoadOrganizationContextAsync(value);
            await OpenDefaultSharedOrPersonalAsync();
        }, busyMessage: $"Cambiando a {value.Name}…");
    }

    // ─── Bóvedas compartidas de la org seleccionada ──────────────────────────

    public ObservableCollection<SharedVaultSummary> SharedVaults { get; } = [];

    public bool HasNoSharedVaults => HasOrganization && SharedVaults.Count == 0;

    [ObservableProperty]
    public partial SharedVaultSummary? SelectedSharedVault { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingAccess), nameof(PendingAccessText))]
    public partial int PendingAccessCount { get; set; }

    public bool HasPendingAccess => PendingAccessCount > 0;

    public string PendingAccessText => PendingAccessCount == 1
        ? "⏳ 1 bóveda esperando acceso"
        : $"⏳ {PendingAccessCount} bóvedas esperando acceso";

    partial void OnSelectedSharedVaultChanged(SharedVaultSummary? value)
    {
        if (!_suppressVaultSelection && value is not null)
            _ = RunAsync(() => OpenSharedCoreAsync(value), busyMessage: "Abriendo la bóveda…");
    }

    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    // ─── Comandos de la barra lateral ────────────────────────────────────────

    [RelayCommand]
    private Task OpenPersonal() => RunAsync(OpenPersonalCoreAsync, busyMessage: "Abriendo la bóveda…");

    [RelayCommand]
    private Task RefreshSharedVaults() => RunAsync(async () =>
    {
        if (SelectedOrganization is { } org) await LoadOrganizationContextAsync(org);
    });

    [RelayCommand]
    private void NewSharedVault()
    {
        if (SelectedOrganization is not { IsAdmin: true } org) return;

        ClosePage();
        SelectVault(null);
        CurrentPage = new CreateSharedVaultViewModel(
            _vaults, _session, org.Id,
            onCreated: created => _ = RunAsync(async () =>
            {
                await RefreshSharedVaultsCoreAsync();
                var summary = SharedVaults.FirstOrDefault(v => v.Id == created.Id) ?? created;
                SelectVault(summary);
                await OpenSharedCoreAsync(summary);
            }),
            onCancel: () => _ = RunAsync(OpenDefaultSharedOrPersonalAsync, busyMessage: "Abriendo la bóveda…"));
    }

    [RelayCommand]
    private void ShowOrganizationMembers()
    {
        if (SelectedOrganization is not { IsAdmin: true } org) return;

        ClosePage();
        SelectVault(null);
        var page = new OrgMembersViewModel(_organizations, _session, org);
        CurrentPage = page;
        _ = page.LoadAsync();
    }

    [RelayCommand]
    private void ShowInvitations()
    {
        if (SelectedOrganization is not { IsAdmin: true } org) return;

        ClosePage();
        SelectVault(null);
        var page = new InvitationsViewModel(_organizations, _clipboard, _session, org, SharedVaults.ToList());
        CurrentPage = page;
        _ = page.LoadAsync();
    }

    [RelayCommand]
    private void ShowOrganizationSettings()
    {
        if (SelectedOrganization is not { IsAdmin: true } org) return;

        ClosePage();
        SelectVault(null);
        var page = new OrganizationSettingsViewModel(
            _organizations, _session, org,
            onRenamed: renamed => ReplaceOrganization(renamed),
            onDeleted: name => _ = RunAsync(async () =>
            {
                await LoadOrganizationsAsync(null);
                if (Organizations.Count == 0) ShowWelcome();
                else await OpenDefaultSharedOrPersonalAsync();
                InfoMessage = $"La organización “{name}” fue eliminada.";
            }, busyMessage: "Actualizando…"),
            onExport: () => ShowExportDialogAsync(org.Id),
            vaultCount: SharedVaults.Count);
        CurrentPage = page;
        _ = page.LoadAsync();
    }

    [RelayCommand]
    private void CreateOrganization()
    {
        ClosePage();
        SelectVault(null);
        CurrentPage = new CreateOrganizationViewModel(
            _organizations, _session,
            onCreated: created => _ = RunAsync(async () =>
            {
                await LoadOrganizationsAsync(created.Id);
                await OpenDefaultSharedOrPersonalAsync();
                InfoMessage = $"Organización “{created.Name}” creada. Las invitaciones se generan desde Administración.";
            }, busyMessage: "Abriendo la organización…"),
            onCancel: BackFromOrganizationForm);
    }

    [RelayCommand]
    private void JoinOrganization()
    {
        ClosePage();
        SelectVault(null);
        CurrentPage = new JoinOrganizationViewModel(
            _organizations, _session,
            onJoined: joined => _ = RunAsync(async () =>
            {
                await LoadOrganizationsAsync(joined.Id);
                await OpenDefaultSharedOrPersonalAsync();
                InfoMessage = $"Ya es parte de “{joined.Name}”.";
            }, busyMessage: "Abriendo la organización…"),
            onCancel: BackFromOrganizationForm);
    }

    /// <summary>Perfil del usuario: se abre al hacer clic en el nombre de la barra lateral.</summary>
    [RelayCommand]
    private void ShowProfile()
    {
        ClosePage();
        SelectVault(null);
        var page = new ProfileViewModel(
            _profiles, _account, _dialogs, _session, Organizations.ToList(),
            onNameChanged: () => OnPropertyChanged(nameof(Greeting)),
            onExport: () => ShowExportDialogAsync(null),
            onOpenBackup: OpenBackupAsync);
        CurrentPage = page;
        _ = page.LoadAsync();
    }

    // ─── Respaldos ───────────────────────────────────────────────────────────

    /// <summary>Diálogo de exportar; con <paramref name="orgId"/> ya viene elegida esa organización.</summary>
    private async Task ShowExportDialogAsync(string? orgId)
    {
        var export = new ExportBackupViewModel(_backups, _files, _clipboard, _session, Organizations.ToList(), orgId, onClose: _dialogs.CloseCurrent);
        await _dialogs.ShowAsync(export, "Exportar credenciales", width: 580, canClose: () => export.CanClose);
    }

    /// <summary>
    /// Elige un archivo, lee su encabezado (si no es un respaldo válido, lanza el error a quien llama)
    /// y abre el visor. Las bóvedas compartidas con las que se compara son las de la organización
    /// seleccionada en la barra lateral. Al cerrar el visor se vuelve al perfil.
    /// </summary>
    private async Task OpenBackupAsync()
    {
        var file = await _files.PickBackupAsync();
        if (file is null) return;

        var package = _backups.Read(file.Content);

        ClosePage();
        SelectVault(null);
        var page = new BackupViewerViewModel(
            _backups, _vaults, _clipboard, _session, package, file.Name,
            SelectedOrganization, SharedVaults.ToList(),
            onClose: ShowProfile);
        CurrentPage = page;
        _ = page.LoadAsync();
    }

    [RelayCommand]
    private void SignOut()
    {
        EndSession();
        _nav.GoToLogin("Sesión cerrada. Las llaves se borraron de la memoria.");
    }

    /// <summary>
    /// Cierra la bóveda abierta (su clave se borra), borra la llave privada de la sesión y olvida
    /// el token. Se usa al cerrar sesión y al cerrar la ventana.
    /// </summary>
    public void EndSession()
    {
        ClosePage();
        _account.SignOut(_session);
    }

    // ─── Navegación interna ──────────────────────────────────────────────────

    private void ShowWelcome()
    {
        ClosePage();
        SelectVault(null);
        CurrentPage = new OrganizationWelcomeViewModel(
            onCreate: CreateOrganization,
            onJoin: JoinOrganization,
            onSkip: () => _ = RunAsync(OpenPersonalCoreAsync));
    }

    /// <summary>
    /// Al cancelar crear/unirse se regresa a la organización que estaba seleccionada (su "General"
    /// o la primera bóveda), para no perder el contexto. Sin organizaciones se vuelve a la bienvenida.
    /// </summary>
    private void BackFromOrganizationForm()
    {
        if (Organizations.Count == 0) ShowWelcome();
        else _ = RunAsync(OpenDefaultSharedOrPersonalAsync, busyMessage: "Abriendo la bóveda…");
    }

    private async Task OpenPersonalCoreAsync()
    {
        ClosePage();
        SelectVault(null);
        var vault = await _vaults.OpenPersonalVaultAsync(_session);
        var page = new VaultItemsViewModel(vault, _clipboard, _dialogs);
        CurrentPage = page;
        await page.LoadAsync();
    }

    private async Task OpenSharedCoreAsync(SharedVaultSummary summary)
    {
        if (SelectedOrganization is not { } org) return;

        ClosePage();
        var vault = await _vaults.OpenSharedVaultAsync(_session, org.Id, summary.Id);
        Action? manageMembers = org.IsAdmin ? () => ShowVaultMembers(org, summary, vault.Name) : null;
        var page = new VaultItemsViewModel(vault, _clipboard, _dialogs, manageMembers, org.Name);
        CurrentPage = page;
        await page.LoadAsync();
    }

    /// <summary>
    /// Abre la bóveda "General" de la organización seleccionada; si no existe (p. ej. fue renombrada
    /// o no se tiene acceso), la primera compartida; si no hay ninguna, la personal.
    /// </summary>
    private async Task OpenDefaultSharedOrPersonalAsync()
    {
        var target = SharedVaults.FirstOrDefault(v => v.Name == "General") ?? SharedVaults.FirstOrDefault();
        if (target is null)
        {
            await OpenPersonalCoreAsync();
            return;
        }

        SelectVault(target);
        await OpenSharedCoreAsync(target);
    }

    private void ShowVaultMembers(OrgSummary org, SharedVaultSummary vault, string vaultName)
    {
        // La bóveda se cierra: si se quita a alguien, la clave rota y la abierta quedaría vieja
        string vaultId = vault.Id;
        ClosePage();
        var page = new VaultMembersViewModel(
            _vaults, _organizations, _session, org, vault, vaultName,
            onBack: () => _ = RunAsync(async () =>
            {
                await RefreshSharedVaultsCoreAsync();
                var summary = SharedVaults.FirstOrDefault(v => v.Id == vaultId);
                if (summary is not null)
                {
                    SelectVault(summary);
                    await OpenSharedCoreAsync(summary);
                }
                else
                {
                    await OpenDefaultSharedOrPersonalAsync();
                }
            }, busyMessage: "Abriendo la bóveda…"),
            onDeleted: name => _ = RunAsync(async () =>
            {
                await RefreshSharedVaultsCoreAsync();
                await OpenDefaultSharedOrPersonalAsync();
                InfoMessage = $"La bóveda “{name}” fue eliminada.";
            }, busyMessage: "Actualizando…"));
        CurrentPage = page;
        _ = page.LoadAsync();
    }

    // ─── Carga de datos ──────────────────────────────────────────────────────

    /// <summary>Recarga la lista de organizaciones y selecciona la preferida (o la primera).</summary>
    private async Task LoadOrganizationsAsync(string? preferredOrgId)
    {
        var orgs = await _organizations.ListMyOrganizationsAsync(_session);

        Organizations.Clear();
        foreach (var org in orgs) Organizations.Add(org);
        OnPropertyChanged(nameof(HasNoOrganizations));

        var selected = Organizations.FirstOrDefault(o => o.Id == preferredOrgId) ?? Organizations.FirstOrDefault();
        SelectOrganization(selected);

        if (selected is not null) await LoadOrganizationContextAsync(selected);
        else
        {
            SharedVaults.Clear();
            PendingAccessCount = 0;
            OnPropertyChanged(nameof(HasNoSharedVaults));
        }
    }

    /// <summary>
    /// Al entrar a una org: si se es admin, se cumplen las concesiones pendientes posibles;
    /// luego se cargan sus bóvedas y cuántas siguen esperando acceso para este usuario.
    /// </summary>
    private async Task LoadOrganizationContextAsync(OrgSummary org)
    {
        _preferences.SetLastOrgId(_session.Uid, org.Id);

        if (org.IsAdmin)
        {
            int fulfilled = await _organizations.FulfillPendingGrantsAsync(_session, org.Id);
            if (fulfilled > 0)
                InfoMessage = $"Se concedió acceso pendiente en {fulfilled} bóveda(s) a miembros nuevos.";
        }

        await RefreshSharedVaultsCoreAsync();
        PendingAccessCount = await _organizations.CountMyPendingGrantsAsync(_session, org.Id);
    }

    private async Task RefreshSharedVaultsCoreAsync()
    {
        string? selectedId = SelectedSharedVault?.Id;
        SharedVaults.Clear();

        if (SelectedOrganization is { } org)
        {
            foreach (var vault in await _vaults.ListSharedVaultsAsync(_session, org.Id))
                SharedVaults.Add(vault);
        }

        SelectVault(SharedVaults.FirstOrDefault(v => v.Id == selectedId));
        OnPropertyChanged(nameof(HasNoSharedVaults));
    }

    /// <summary>Reemplaza una organización de la lista (p. ej. tras renombrarla) manteniéndola seleccionada.</summary>
    private void ReplaceOrganization(OrgSummary updated)
    {
        int index = Organizations.ToList().FindIndex(o => o.Id == updated.Id);
        if (index < 0) return;

        Organizations[index] = updated;
        SelectOrganization(updated);
    }

    /// <summary>Cambia la selección de bóveda en la barra lateral sin abrirla.</summary>
    private void SelectVault(SharedVaultSummary? summary)
    {
        _suppressVaultSelection = true;
        SelectedSharedVault = summary;
        _suppressVaultSelection = false;
    }

    /// <summary>Cambia la organización seleccionada sin disparar la recarga.</summary>
    private void SelectOrganization(OrgSummary? org)
    {
        _suppressOrgSelection = true;
        SelectedOrganization = org;
        _suppressOrgSelection = false;
    }

    /// <summary>Cierra la página actual; si es una bóveda, su clave se borra de la memoria.</summary>
    private void ClosePage()
    {
        (CurrentPage as IDisposable)?.Dispose();
        CurrentPage = null;
    }
}
