using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Auth.Register;

/// <summary>Paso 1 del registro: datos de la cuenta y contraseña maestra.</summary>
public partial class RegisterViewModel : ViewModelBase
{
    private static readonly IBrush EmptySegment = new SolidColorBrush(Color.Parse("#2E2840"));
    private static readonly IBrush WeakBrush = new SolidColorBrush(Color.Parse("#E0656B"));
    private static readonly IBrush FairBrush = new SolidColorBrush(Color.Parse("#E8B65E"));
    private static readonly IBrush StrongBrush = new SolidColorBrush(Color.Parse("#4FB3AC"));
    private static readonly IBrush UnbreakableBrush = new SolidColorBrush(Color.Parse("#D65A8B"));
    private static readonly IBrush OkBrush = StrongBrush;
    private static readonly IBrush PendingBrush = new SolidColorBrush(Color.Parse("#6E6780"));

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
    [NotifyPropertyChangedFor(nameof(Strength), nameof(HasStrength), nameof(StrengthText), nameof(StrengthBrush),
        nameof(StrengthSegments), nameof(HasMinLength), nameof(MinLengthBrush), nameof(MinLengthText),
        nameof(HasNoCommonWords), nameof(NoCommonWordsBrush), nameof(IsConfirmMismatch))]
    public partial string Password { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RegisterCommand))]
    [NotifyPropertyChangedFor(nameof(IsConfirmMismatch))]
    public partial string ConfirmPassword { get; set; }

    [ObservableProperty]
    public partial bool IsPasswordVisible { get; set; }

    [RelayCommand]
    private void TogglePasswordVisibility() => IsPasswordVisible = !IsPasswordVisible;

    // ─── Fuerza y requisitos ─────────────────────────────────────────────────

    public PasswordStrengthResult Strength => PasswordStrength.Evaluate(Password);

    public bool HasStrength => Strength.Score > 0;

    public string StrengthText => HasStrength ? $"{Strength.Label} · {Strength.Detail}" : "";

    public IBrush StrengthBrush => Strength.Score switch
    {
        1 => WeakBrush,
        2 => FairBrush,
        6 => UnbreakableBrush,
        _ => StrongBrush
    };

    public IReadOnlyList<IBrush> StrengthSegments =>
        Enumerable.Range(1, 6).Select(i => i <= Strength.Score ? StrengthBrush : EmptySegment).ToList();

    public bool HasMinLength => Password.Length >= AccountService.MinPasswordLength;

    public string MinLengthText => $"{AccountService.MinPasswordLength} o más caracteres";

    public IBrush MinLengthBrush => HasMinLength ? OkBrush : PendingBrush;

    public bool HasNoCommonWords => Password.Length > 0 && Strength.Detail != PasswordStrength.CommonWordDetail;

    public IBrush NoCommonWordsBrush => HasNoCommonWords ? OkBrush : PendingBrush;

    /// <summary>Solo se marca cuando ya se escribió algo en "Repetir".</summary>
    public bool IsConfirmMismatch => ConfirmPassword.Length > 0 && ConfirmPassword != Password;

    // ─── Acciones ────────────────────────────────────────────────────────────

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
