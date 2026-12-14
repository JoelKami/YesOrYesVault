using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.ViewModels;

public partial class LoginViewModel : ViewModelBase
{
    private readonly AccountService _account;
    private readonly INavigator _nav;

    public LoginViewModel(AccountService account, INavigator nav)
    {
        _account = account;
        _nav = nav;
        Email = "";
        Password = "";
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string Email { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string Password { get; set; }

    private bool CanLogin() => !string.IsNullOrWhiteSpace(Email) && Password.Length > 0;

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private Task LoginAsync() => RunAsync(async () =>
    {
        string email = Email;
        var result = await _account.LoginAsync(email, Password);
        Password = "";

        switch (result.Status)
        {
            case LoginStatus.Unlocked:
                _nav.GoToHome(result.Session!);
                break;
            case LoginStatus.EmailNotVerified:
            case LoginStatus.RegistrationIncomplete:
                _nav.GoToCompleteRegistration(result.Context!, null);
                break;
            case LoginStatus.DeviceNotRegistered:
                _nav.GoToNewDevice(result.Context!);
                break;
            case LoginStatus.PendingApproval:
                _nav.GoToPendingApproval(email);
                break;
        }
    }, busyMessage: "Verificando… Windows te pedirá tu huella.");

    [RelayCommand]
    private void GoToRegister() => _nav.GoToRegister();
}
