using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Auth.Login;

/// <summary>
/// Inicio de sesión normal: contraseña maestra + huella de este equipo. Cada factor aceptado
/// se marca con un "Yes!" en el panel izquierdo; con los dos, se espera un momento y se entra.
/// </summary>
public partial class LoginViewModel : ViewModelBase
{
    /// <summary>Pausa para ver los dos "Yes!" antes de entrar.</summary>
    private static readonly TimeSpan CelebrationDelay = TimeSpan.FromSeconds(1.5);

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

    [ObservableProperty]
    public partial bool IsPasswordVisible { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaitingFingerprint))]
    public partial bool IsPasswordAccepted { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaitingFingerprint))]
    public partial bool IsFingerprintAccepted { get; set; }

    /// <summary>Contraseña aceptada y Windows pidiendo la huella.</summary>
    public bool IsWaitingFingerprint => IsPasswordAccepted && !IsFingerprintAccepted && IsBusy;

    // IsBusy vive en ViewModelBase: se escucha aquí para recalcular IsWaitingFingerprint
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsBusy)) OnPropertyChanged(nameof(IsWaitingFingerprint));
    }

    private bool CanLogin() => !string.IsNullOrWhiteSpace(Email) && Password.Length > 0;

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private Task LoginAsync() => RunAsync(async () =>
    {
        string email = Email;
        IsPasswordAccepted = false;
        IsFingerprintAccepted = false;

        // Progress<T> regresa al hilo de la interfaz para actualizar las tarjetas
        var progress = new Progress<LoginStage>(stage =>
        {
            if (stage == LoginStage.PasswordAccepted)
            {
                IsPasswordAccepted = true;
                InfoMessage = "Contraseña correcta. Windows pedirá la huella.";
            }
            else if (stage == LoginStage.FingerprintAccepted)
            {
                IsFingerprintAccepted = true;
            }
        });

        try
        {
            var result = await _account.LoginAsync(email, Password, progress);
            Password = "";

            if (result.Status == LoginStatus.Unlocked)
            {
                IsPasswordAccepted = true;
                IsFingerprintAccepted = true;
                InfoMessage = "Las dos dijeron yes. Abriendo la bóveda…";
                await Task.Delay(CelebrationDelay);
            }

            _nav.GoToLoginResult(result, email);
        }
        catch
        {
            IsPasswordAccepted = false;
            IsFingerprintAccepted = false;
            throw;
        }
    }, busyMessage: "Verificando la contraseña…");

    [RelayCommand]
    private void TogglePasswordVisibility() => IsPasswordVisible = !IsPasswordVisible;

    [RelayCommand]
    private void GoToRegister() => _nav.GoToRegister();

    [RelayCommand]
    private void GoToRecoveryLogin() => _nav.GoToRecoveryLogin();
}
