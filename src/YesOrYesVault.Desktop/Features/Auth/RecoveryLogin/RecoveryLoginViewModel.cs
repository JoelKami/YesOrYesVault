using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Auth.RecoveryLogin;

/// <summary>
/// Inicio de sesión con contraseña + código de recuperación (sin huella).
/// Al entrar, este equipo se vuelve a registrar con Windows Hello.
/// </summary>
public partial class RecoveryLoginViewModel : ViewModelBase
{
    private readonly AccountService _account;
    private readonly INavigator _nav;

    public RecoveryLoginViewModel(AccountService account, INavigator nav)
    {
        _account = account;
        _nav = nav;
        Email = "";
        Password = "";
        RecoveryCode = "";
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string Email { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string Password { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string RecoveryCode { get; set; }

    private bool CanLogin() =>
        !string.IsNullOrWhiteSpace(Email)
        && Password.Length > 0
        && RecoveryCode.Replace("-", "").Replace(" ", "").Length >= 32;

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private Task LoginAsync() => RunAsync(async () =>
    {
        string email = Email;
        var result = await _account.LoginWithRecoveryCodeAsync(email, Password, RecoveryCode);
        Password = "";
        RecoveryCode = "";
        _nav.GoToLoginResult(result, email);
    }, busyMessage: "Abriendo la llave con el código… después Windows pedirá la huella dos veces para registrar este equipo.");

    [RelayCommand]
    private void Back() => _nav.GoToLogin();
}
