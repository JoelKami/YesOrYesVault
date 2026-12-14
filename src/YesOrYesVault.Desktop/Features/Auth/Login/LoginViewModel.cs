using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Auth.Login;

/// <summary>Inicio de sesión normal: contraseña maestra + huella de este equipo.</summary>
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
        _nav.GoToLoginResult(result, email);
    }, busyMessage: "Verificando… Windows pedirá la huella.");

    [RelayCommand]
    private void GoToRegister() => _nav.GoToRegister();

    [RelayCommand]
    private void GoToRecoveryLogin() => _nav.GoToRecoveryLogin();
}
