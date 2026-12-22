using YesOrYesVault.Desktop.Features.Auth.CompleteRegistration;
using YesOrYesVault.Desktop.Features.Auth.Login;
using YesOrYesVault.Desktop.Features.Auth.RecoveryCode;
using YesOrYesVault.Desktop.Features.Auth.RecoveryLogin;
using YesOrYesVault.Desktop.Features.Auth.Register;
using YesOrYesVault.Desktop.Features.Vault.Workspace;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Desktop.Shell;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Backup;
using YesOrYesVault.Infrastructure.Organizations;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Navigation;

/// <summary>
/// Único lugar donde se crean los ViewModels de cada pantalla y se colocan en el shell.
/// Una pantalla nueva implica un método nuevo aquí y en <see cref="INavigator"/>.
/// </summary>
public sealed class Navigator : INavigator
{
    private readonly ShellViewModel _shell;
    private readonly AccountService _account;
    private readonly VaultService _vaults;
    private readonly OrganizationService _organizations;
    private readonly ClipboardService _clipboard;
    private readonly DialogService _dialogs;
    private readonly LocalPreferencesStore _preferences;
    private readonly ProfileService _profiles;
    private readonly BackupService _backups;
    private readonly FileDialogService _files;

    public Navigator(
        ShellViewModel shell, AccountService account, VaultService vaults, OrganizationService organizations,
        ClipboardService clipboard, DialogService dialogs, LocalPreferencesStore preferences,
        ProfileService profiles, BackupService backups, FileDialogService files)
    {
        _shell = shell;
        _account = account;
        _vaults = vaults;
        _organizations = organizations;
        _clipboard = clipboard;
        _dialogs = dialogs;
        _preferences = preferences;
        _profiles = profiles;
        _backups = backups;
        _files = files;
    }

    public void GoToLogin(string? info = null) =>
        _shell.CurrentPage = new LoginViewModel(_account, this) { InfoMessage = info };

    public void GoToRegister() =>
        _shell.CurrentPage = new RegisterViewModel(_account, this);

    public void GoToRecoveryLogin() =>
        _shell.CurrentPage = new RecoveryLoginViewModel(_account, this);

    public void GoToCompleteRegistration(AccountContext context, string? nombreCompleto) =>
        _shell.CurrentPage = new CompleteRegistrationViewModel(_account, this, context, nombreCompleto);

    public void GoToRecoveryCode(VaultSession session, string recoveryCode) =>
        _shell.CurrentPage = new RecoveryCodeViewModel(_account, this, session, recoveryCode);

    /// <summary>Equipo no registrado: la misma pantalla de "Entrar con código", ya con la contraseña verificada.</summary>
    public void GoToNewDevice(AccountContext context) =>
        _shell.CurrentPage = new RecoveryLoginViewModel(_account, this, context);

    public void GoToHome(VaultSession session) =>
        _shell.CurrentPage = new VaultWorkspaceViewModel(
            _account, _vaults, _organizations, _profiles, _backups, _clipboard, _dialogs, _files, _preferences, this, session);

    public void GoToLoginResult(LoginResult result, string email)
    {
        switch (result.Status)
        {
            case LoginStatus.Unlocked:
                GoToHome(result.Session!);
                break;
            case LoginStatus.EmailNotVerified:
            case LoginStatus.RegistrationIncomplete:
                GoToCompleteRegistration(result.Context!, null);
                break;
            case LoginStatus.DeviceNotRegistered:
                GoToNewDevice(result.Context!);
                break;
        }
    }
}
