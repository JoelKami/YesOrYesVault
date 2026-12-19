using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Profile;

/// <summary>
/// Diálogo del cambio de contraseña maestra: contraseña actual, nueva (con medidor de fuerza) y
/// confirmación → una huella → código de recuperación nuevo. Mientras el código no se marque como
/// guardado, el diálogo no se puede cerrar (ver <see cref="CanClose"/>).
/// </summary>
public partial class ChangeMasterPasswordViewModel : ViewModelBase
{
    private static readonly IBrush EmptySegment = new SolidColorBrush(Color.Parse("#2E2840"));
    private static readonly IBrush WeakBrush = new SolidColorBrush(Color.Parse("#E0656B"));
    private static readonly IBrush FairBrush = new SolidColorBrush(Color.Parse("#E8B65E"));
    private static readonly IBrush StrongBrush = new SolidColorBrush(Color.Parse("#4FB3AC"));
    private static readonly IBrush UnbreakableBrush = new SolidColorBrush(Color.Parse("#D65A8B"));
    private static readonly IBrush PendingBrush = new SolidColorBrush(Color.Parse("#6E6780"));

    private readonly AccountService _account;
    private readonly VaultSession _session;
    private readonly Action _onClose;

    public ChangeMasterPasswordViewModel(AccountService account, VaultSession session, Action onClose)
    {
        _account = account;
        _session = session;
        _onClose = onClose;
        CurrentPassword = "";
        NewPassword = "";
        ConfirmPassword = "";
        RecoveryCode = "";
    }

    /// <summary>Resultado del cambio; null si no se completó (o se canceló).</summary>
    public PasswordChangeResult? Result { get; private set; }

    // ─── Formulario ──────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChangeCommand))]
    public partial string CurrentPassword { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChangeCommand))]
    [NotifyPropertyChangedFor(nameof(Strength), nameof(HasStrength), nameof(StrengthText), nameof(StrengthBrush),
        nameof(StrengthSegments), nameof(MinLengthBrush), nameof(IsConfirmMismatch), nameof(IsSameAsCurrent))]
    public partial string NewPassword { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChangeCommand))]
    [NotifyPropertyChangedFor(nameof(IsConfirmMismatch))]
    public partial string ConfirmPassword { get; set; }

    [ObservableProperty]
    public partial bool IsPasswordVisible { get; set; }

    [RelayCommand]
    private void TogglePasswordVisibility() => IsPasswordVisible = !IsPasswordVisible;

    public PasswordStrengthResult Strength => PasswordStrength.Evaluate(NewPassword);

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

    public string MinLengthText => $"{AccountService.MinPasswordLength} o más caracteres";

    public IBrush MinLengthBrush => NewPassword.Length >= AccountService.MinPasswordLength ? StrongBrush : PendingBrush;

    /// <summary>Solo se marca cuando ya se escribió algo en "Repetir".</summary>
    public bool IsConfirmMismatch => ConfirmPassword.Length > 0 && ConfirmPassword != NewPassword;

    public bool IsSameAsCurrent => NewPassword.Length > 0 && NewPassword == CurrentPassword;

    private bool CanChange() =>
        CurrentPassword.Length > 0
        && NewPassword.Length >= AccountService.MinPasswordLength
        && NewPassword == ConfirmPassword
        && NewPassword != CurrentPassword;

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task ChangeAsync() => RunAsync(async () =>
    {
        var progress = new Progress<PasswordChangeStage>(stage => InfoMessage = stage switch
        {
            PasswordChangeStage.Verifying => "Comprobando la contraseña actual…",
            PasswordChangeStage.Fingerprint => "Pon tu huella para volver a cifrar la llave de este equipo…",
            _ => "Guardando y cambiando la contraseña…"
        });

        var result = await _account.ChangeMasterPasswordAsync(_session, CurrentPassword, NewPassword, progress);

        CurrentPassword = NewPassword = ConfirmPassword = "";
        Result = result;
        RecoveryCode = result.RecoveryCode;
        IsDone = true;
        InfoMessage = result.Completed
            ? null
            : "La contraseña ya cambió. Falta un último ajuste que se termina solo al volver a iniciar sesión.";
    }, busyMessage: "Comprobando la contraseña actual…");

    // ─── Código de recuperación nuevo ────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsForm))]
    public partial bool IsDone { get; set; }

    public bool IsForm => !IsDone;

    [ObservableProperty]
    public partial string RecoveryCode { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FinishCommand))]
    public partial bool Saved { get; set; }

    /// <summary>No se cierra a mitad del cambio ni con el código nuevo sin confirmar.</summary>
    public bool CanClose => !IsBusy && (!IsDone || Saved);

    /// <summary>
    /// Los string de .NET no se pueden sobrescribir con ceros; lo posible es dejar de referenciarlo
    /// (aquí y en el TextBox, vía binding) para que el recolector de basura lo descarte.
    /// </summary>
    [RelayCommand(CanExecute = nameof(Saved))]
    private void Finish()
    {
        RecoveryCode = string.Empty;
        _onClose();
    }

    [RelayCommand]
    private void Cancel()
    {
        if (IsBusy) return;
        CurrentPassword = NewPassword = ConfirmPassword = "";
        _onClose();
    }
}
