using YesOrYesVault.Desktop.Features.Auth.CompleteRegistration;
using YesOrYesVault.Desktop.Features.Auth.Login;
using YesOrYesVault.Desktop.Features.Auth.NewDevice;
using YesOrYesVault.Desktop.Features.Auth.PendingApproval;
using YesOrYesVault.Desktop.Features.Auth.RecoveryCode;
using YesOrYesVault.Desktop.Features.Auth.RecoveryLogin;
using YesOrYesVault.Desktop.Features.Auth.Register;
using YesOrYesVault.Desktop.Features.Vault.Workspace;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Desktop.Shell;
using YesOrYesVault.Infrastructure.Account;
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
    private readonly CompanyDirectory _directory;
    private readonly ClipboardService _clipboard;
    private readonly DialogService _dialogs;

    public Navigator(
        ShellViewModel shell, AccountService account, VaultService vaults,
        CompanyDirectory directory, ClipboardService clipboard, DialogService dialogs)
    {
        _shell = shell;
        _account = account;
        _vaults = vaults;
        _directory = directory;
        _clipboard = clipboard;
        _dialogs = dialogs;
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
        _shell.CurrentPage = new RecoveryCodeViewModel(this, session, recoveryCode);

    public void GoToNewDevice(AccountContext context) =>
        _shell.CurrentPage = new NewDeviceViewModel(_account, this, context);

    public void GoToPendingApproval(string email) =>
        _shell.CurrentPage = new PendingApprovalViewModel(this, email);

    public void GoToHome(VaultSession session) =>
        _shell.CurrentPage = new VaultWorkspaceViewModel(_account, _vaults, _directory, _clipboard, _dialogs, this, session);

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
            case LoginStatus.PendingApproval:
                GoToPendingApproval(email);
                break;
        }
    }
}
