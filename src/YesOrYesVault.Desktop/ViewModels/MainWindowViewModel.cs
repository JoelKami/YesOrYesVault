using CommunityToolkit.Mvvm.ComponentModel;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.ViewModels;

/// <summary>Contenedor de la ventana: muestra la pantalla actual y se encarga de la navegación.</summary>
public partial class MainWindowViewModel : ViewModelBase, INavigator
{
    private readonly AccountService _account;

    public MainWindowViewModel(AccountService account)
    {
        _account = account;
        CurrentPage = new LoginViewModel(account, this);
    }

    [ObservableProperty]
    public partial ViewModelBase CurrentPage { get; set; }

    public void GoToLogin(string? info = null) =>
        CurrentPage = new LoginViewModel(_account, this) { InfoMessage = info };

    public void GoToRegister() =>
        CurrentPage = new RegisterViewModel(_account, this);

    public void GoToCompleteRegistration(AccountContext context, string? nombreCompleto) =>
        CurrentPage = new CompleteRegistrationViewModel(_account, this, context, nombreCompleto);

    public void GoToRecoveryCode(VaultSession session, string recoveryCode) =>
        CurrentPage = new RecoveryCodeViewModel(this, session, recoveryCode);

    public void GoToNewDevice(AccountContext context) =>
        CurrentPage = new NewDeviceViewModel(_account, this, context);

    public void GoToPendingApproval(string email) =>
        CurrentPage = new PendingApprovalViewModel(this, email);

    public void GoToHome(VaultSession session) =>
        CurrentPage = new HomeViewModel(_account, this, session);
}
