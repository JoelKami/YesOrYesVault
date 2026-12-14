using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.ViewModels;

public partial class RegisterViewModel : ViewModelBase
{
    private readonly AccountService _account;
    private readonly INavigator _nav;

    public RegisterViewModel(AccountService account, INavigator nav)
    {
        _account = account;
        _nav = nav;
        NombreCompleto = "";
        Email = "";
        Password = "";
        ConfirmPassword = "";
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RegisterCommand))]
    public partial string NombreCompleto { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RegisterCommand))]
    public partial string Email { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RegisterCommand))]
    [NotifyPropertyChangedFor(nameof(PasswordHint))]
    public partial string Password { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RegisterCommand))]
    [NotifyPropertyChangedFor(nameof(PasswordHint))]
    public partial string ConfirmPassword { get; set; }

    public string PasswordHint
    {
        get
        {
            if (Password.Length == 0) return $"Mínimo {AccountService.MinPasswordLength} caracteres. Una frase larga es mejor que una palabra rara.";
            if (Password.Length < AccountService.MinPasswordLength) return $"Faltan {AccountService.MinPasswordLength - Password.Length} caracteres.";
            if (ConfirmPassword.Length > 0 && ConfirmPassword != Password) return "Las contraseñas no coinciden.";
            return "✓ Longitud correcta. Guárdala bien: si la olvidas, nadie puede recuperar tu bóveda.";
        }
    }

    private bool CanRegister() =>
        !string.IsNullOrWhiteSpace(NombreCompleto)
        && Email.Contains('@')
        && Password.Length >= AccountService.MinPasswordLength
        && Password == ConfirmPassword;

    [RelayCommand(CanExecute = nameof(CanRegister))]
    private Task RegisterAsync() => RunAsync(async () =>
    {
        var context = await _account.StartRegistrationAsync(Email, Password);
        Password = "";
        ConfirmPassword = "";
        _nav.GoToCompleteRegistration(context, NombreCompleto);
    }, busyMessage: "Creando tu cuenta…");

    [RelayCommand]
    private void Back() => _nav.GoToLogin();
}
