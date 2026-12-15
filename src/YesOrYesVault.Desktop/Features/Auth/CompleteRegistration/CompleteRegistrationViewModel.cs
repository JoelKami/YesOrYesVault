using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Auth.CompleteRegistration;

/// <summary>
/// Pasos 2 y 3 del registro: espera la verificación del correo (paso 2) y luego registra este
/// equipo con Windows Hello, que pide la huella dos veces (paso 3). Al terminar pasa al código
/// de recuperación (paso 4).
/// </summary>
public partial class CompleteRegistrationViewModel : ViewModelBase
{
    private static readonly TimeSpan DoneDelay = TimeSpan.FromSeconds(1);

    private static readonly IBrush PendingBrush = new SolidColorBrush(Color.Parse("#2E2840"));
    private static readonly IBrush ActiveBrush = new SolidColorBrush(Color.Parse("#4FB3AC"));
    private static readonly IBrush DoneBrush = new SolidColorBrush(Color.Parse("#D65A8B"));

    private readonly AccountService _account;
    private readonly INavigator _nav;
    private readonly AccountContext _context;

    public CompleteRegistrationViewModel(
        AccountService account, INavigator nav, AccountContext context, string? nombreCompleto)
    {
        _account = account;
        _nav = nav;
        _context = context;
        NombreCompleto = nombreCompleto ?? "";
        CurrentStep = 2;
    }

    public string Email => _context.Email;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand))]
    public partial string NombreCompleto { get; set; }

    // ─── Paso actual ─────────────────────────────────────────────────────────

    /// <summary>2 = verificar correo · 3 = registrar el equipo con la huella.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVerifyingEmail), nameof(IsRegisteringDevice), nameof(Title), nameof(PasswordAccepted))]
    public partial int CurrentStep { get; set; }

    public bool IsVerifyingEmail => CurrentStep == 2;

    public bool IsRegisteringDevice => CurrentStep == 3;

    public string Title => IsRegisteringDevice ? "Registra este equipo" : "Verifica tu correo";

    /// <summary>0 = aún no · 1 = pidiendo la huella 1 · 2 = pidiendo la huella 2 · 3 = las dos listas.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FirstBrush), nameof(SecondBrush), nameof(FirstDone), nameof(SecondDone),
        nameof(FirstText), nameof(SecondText), nameof(WaitingFingerprint), nameof(FingerprintAccepted))]
    public partial int FingerprintStep { get; set; }

    public IBrush FirstBrush => FingerprintStep switch { 1 => ActiveBrush, > 1 => DoneBrush, _ => PendingBrush };

    public IBrush SecondBrush => FingerprintStep switch { 2 => ActiveBrush, > 2 => DoneBrush, _ => PendingBrush };

    public bool FirstDone => FingerprintStep > 1;

    public bool SecondDone => FingerprintStep > 2;

    public string FirstText => FingerprintStep switch
    {
        1 => "Pon tu huella: se crea la llave en el chip del equipo",
        > 1 => "Llave creada en el chip",
        _ => "Crear la llave en el chip del equipo"
    };

    public string SecondText => FingerprintStep switch
    {
        2 => "Pon tu huella otra vez: se firma el reto",
        > 2 => "Reto firmado: este equipo quedó registrado",
        _ => "Firmar el reto con esa llave"
    };

    // Para el panel de la izquierda
    public bool PasswordAccepted => CurrentStep >= 3;

    public bool WaitingFingerprint => FingerprintStep is 1 or 2;

    public bool FingerprintAccepted => FingerprintStep >= 3;

    // ─── Acciones ────────────────────────────────────────────────────────────

    private bool CanContinue() => !string.IsNullOrWhiteSpace(NombreCompleto);

    [RelayCommand(CanExecute = nameof(CanContinue))]
    private Task ContinueAsync() => RunAsync(async () =>
    {
        var progress = new Progress<RegistrationStage>(stage =>
        {
            switch (stage)
            {
                case RegistrationStage.EmailVerified:
                    CurrentStep = 3;
                    InfoMessage = "Correo verificado. Ahora se registra este equipo.";
                    break;
                case RegistrationStage.FirstFingerprint:
                    FingerprintStep = 1;
                    InfoMessage = "Huella 1 de 2. Windows la pedirá para crear la llave.";
                    break;
                case RegistrationStage.SecondFingerprint:
                    FingerprintStep = 2;
                    InfoMessage = "Huella 2 de 2. Una vez más para firmar el reto.";
                    break;
                case RegistrationStage.Finishing:
                    FingerprintStep = 3;
                    InfoMessage = "Las dos huellas listas. Generando el código de recuperación…";
                    break;
            }
        });

        try
        {
            var (session, recoveryCode) = await _account.CompleteRegistrationAsync(_context, NombreCompleto, progress);
            FingerprintStep = 3;
            await Task.Delay(DoneDelay); // un momento para ver el "Yes!" de la huella
            _nav.GoToRecoveryCode(session, recoveryCode);
        }
        catch
        {
            CurrentStep = 2;
            FingerprintStep = 0;
            throw;
        }
    }, busyMessage: "Comprobando que el correo ya esté verificado…");

    [RelayCommand]
    private Task ResendAsync() => RunAsync(async () =>
    {
        await _account.ResendVerificationAsync();
        InfoMessage = $"Correo reenviado a {Email}.";
    });

    [RelayCommand]
    private void Cancel()
    {
        _account.Cancel(_context);
        _nav.GoToLogin();
    }
}
