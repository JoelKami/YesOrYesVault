using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Auth.RecoveryLogin;

/// <summary>
/// Entrar con el código de recuperación y volver a registrar este equipo con Windows Hello (dos huellas).
/// Dos modos:
///   · Desde "Entrar con código": se piden correo, contraseña y código.
///   · Equipo no registrado (el login ya verificó la contraseña): llega con un <see cref="AccountContext"/>
///     y solo se pide el código; la contraseña sale con su "Yes!" desde el inicio.
/// </summary>
public partial class RecoveryLoginViewModel : ViewModelBase
{
    private static readonly TimeSpan CelebrationDelay = TimeSpan.FromSeconds(1.5);

    private static readonly IBrush PendingBrush = new SolidColorBrush(Color.Parse("#2E2840"));
    private static readonly IBrush ActiveBrush = new SolidColorBrush(Color.Parse("#4FB3AC"));
    private static readonly IBrush DoneBrush = new SolidColorBrush(Color.Parse("#D65A8B"));

    private readonly AccountService _account;
    private readonly INavigator _nav;

    /// <summary>Sesión ya abierta con la contraseña (modo equipo no registrado); null en el modo normal.</summary>
    private readonly AccountContext? _context;

    public RecoveryLoginViewModel(AccountService account, INavigator nav, AccountContext? context = null)
    {
        _account = account;
        _nav = nav;
        _context = context;
        Email = context?.Email ?? "";
        Password = "";
        RecoveryCode = "";
        IsPasswordAccepted = context is not null;
    }

    /// <summary>La contraseña ya se verificó en el login: solo falta el código.</summary>
    public bool IsNewDevice => _context is not null;

    public bool AsksForPassword => !IsNewDevice;

    public string Title => IsNewDevice ? "Este equipo no está registrado" : "Entrar con código";

    public string Subtitle => IsNewDevice
        ? "La contraseña es correcta, pero esta PC no tiene la llave de la cuenta (equipo nuevo, Windows reinstalado o Windows Hello reconfigurado). Con el código de recuperación se registra de nuevo."
        : "Para cuando la huella ya no funciona (equipo nuevo, Windows reinstalado, Windows Hello reconfigurado…).   Al entrar, si es el mismo equipo se actualiza su registro, si es otro se registra uno nuevo.";

    public string BackQuestion => IsNewDevice ? "¿Es otra cuenta?" : "¿La huella sí funciona?";

    public string BackText => IsNewDevice ? "Volver al inicio de sesión" : "Iniciar sesión normal";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string Email { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string Password { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string RecoveryCode { get; set; }

    [ObservableProperty]
    public partial bool IsPasswordVisible { get; set; }

    [RelayCommand]
    private void TogglePasswordVisibility() => IsPasswordVisible = !IsPasswordVisible;

    // ─── Progreso (panel izquierdo y huellas) ────────────────────────────────

    [ObservableProperty]
    public partial bool IsPasswordAccepted { get; set; }

    /// <summary>0 = aún no · 1 = huella 1 · 2 = huella 2 · 3 = equipo registrado.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRegisteringDevice), nameof(WaitingFingerprint), nameof(FingerprintAccepted),
        nameof(FirstBrush), nameof(SecondBrush), nameof(FirstDone), nameof(SecondDone), nameof(FirstText), nameof(SecondText))]
    public partial int FingerprintStep { get; set; }

    public bool IsRegisteringDevice => FingerprintStep > 0;

    public bool WaitingFingerprint => FingerprintStep is 1 or 2;

    public bool FingerprintAccepted => FingerprintStep >= 3;

    public IBrush FirstBrush => FingerprintStep switch { 1 => ActiveBrush, > 1 => DoneBrush, _ => PendingBrush };

    public IBrush SecondBrush => FingerprintStep switch { 2 => ActiveBrush, > 2 => DoneBrush, _ => PendingBrush };

    public bool FirstDone => FingerprintStep > 1;

    public bool SecondDone => FingerprintStep > 2;

    public string FirstText => FingerprintStep > 1 ? "Llave creada en el chip" : "Pon tu huella: se crea la llave en el chip del equipo";

    public string SecondText => FingerprintStep > 2 ? "Reto firmado: este equipo quedó registrado" : "Pon tu huella otra vez: se firma el reto";

    // ─── Acciones ────────────────────────────────────────────────────────────

    private bool CanLogin() =>
        (IsNewDevice || (!string.IsNullOrWhiteSpace(Email) && Password.Length > 0))
        && RecoveryCode.Replace("-", "").Replace(" ", "").Length >= 32;

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private Task LoginAsync() => RunAsync(async () =>
    {
        string email = Email;
        IsPasswordAccepted = IsNewDevice;
        FingerprintStep = 0;

        var progress = new Progress<RecoveryStage>(stage =>
        {
            switch (stage)
            {
                case RecoveryStage.PasswordAccepted:
                    IsPasswordAccepted = true;
                    InfoMessage = "Contraseña correcta. Abriendo la llave con el código…";
                    break;
                case RecoveryStage.CodeAccepted:
                    InfoMessage = "Código correcto. Ahora se registra este equipo.";
                    break;
                case RecoveryStage.FirstFingerprint:
                    FingerprintStep = 1;
                    InfoMessage = "Huella 1 de 2. Windows la pedirá para crear la llave.";
                    break;
                case RecoveryStage.SecondFingerprint:
                    FingerprintStep = 2;
                    InfoMessage = "Huella 2 de 2. Una vez más para firmar el reto.";
                    break;
                case RecoveryStage.DeviceRegistered:
                    FingerprintStep = 3;
                    break;
            }
        });

        try
        {
            var result = _context is not null
                ? await _account.RecoverOnThisDeviceAsync(_context, RecoveryCode, progress)
                : await _account.LoginWithRecoveryCodeAsync(email, Password, RecoveryCode, progress);
            Password = "";
            RecoveryCode = "";

            if (result.Status == LoginStatus.Unlocked)
            {
                IsPasswordAccepted = true;
                FingerprintStep = 3;
                InfoMessage = "Este equipo quedó registrado de nuevo. Abriendo la bóveda…";
                await Task.Delay(CelebrationDelay);
            }

            _nav.GoToLoginResult(result, email);
        }
        catch
        {
            // En modo equipo nuevo la contraseña sigue siendo válida: se puede reintentar con otro código
            IsPasswordAccepted = IsNewDevice;
            FingerprintStep = 0;
            throw;
        }
    }, busyMessage: IsNewDevice ? "Abriendo la llave con el código…" : "Verificando la contraseña…");

    [RelayCommand]
    private void Back()
    {
        if (_context is not null) _account.Cancel(_context); // cierra la sesión que abrió el login
        _nav.GoToLogin();
    }
}
