using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Auth.Register;

/// <summary>Paso 1 del registro: datos de la cuenta y contraseña maestra.</summary>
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
            int min = AccountService.MinPasswordLength;
            if (Password.Length == 0) return $"Mínimo {min} caracteres. Una frase larga es mejor que una palabra rara.";
            if (Password.Length < min) return $"Faltan {min - Password.Length} caracteres.";
            if (ConfirmPassword.Length > 0 && ConfirmPassword != Password) return "Las contraseñas no coinciden.";
            return "✓ Longitud correcta. Si se olvida, nadie puede recuperar la bóveda.";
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
    }, busyMessage: "Creando la cuenta…");

    [RelayCommand]
    private void Back() => _nav.GoToLogin();
}
