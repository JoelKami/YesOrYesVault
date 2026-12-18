using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Profile;

/// <summary>
/// Diálogo del código de recuperación nuevo: contraseña maestra → código nuevo. Mientras el código
/// no se marque como guardado, el diálogo no se puede cerrar (ver <see cref="CanClose"/>).
/// </summary>
public partial class RegenerateRecoveryCodeViewModel : ViewModelBase
{
    private readonly AccountService _account;
    private readonly VaultSession _session;
    private readonly Action _onClose;

    public RegenerateRecoveryCodeViewModel(AccountService account, VaultSession session, Action onClose)
    {
        _account = account;
        _session = session;
        _onClose = onClose;
        Password = "";
        RecoveryCode = "";
    }

    /// <summary>Fecha del código nuevo; null si no se generó.</summary>
    public DateTimeOffset? CreatedAt { get; private set; }

    // ─── Contraseña ──────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand))]
    public partial string Password { get; set; }

    private bool CanGenerate() => Password.Length > 0;

    [RelayCommand(CanExecute = nameof(CanGenerate))]
    private Task GenerateAsync() => RunAsync(async () =>
    {
        var result = await _account.RegenerateRecoveryCodeAsync(_session, Password);
        Password = "";
        CreatedAt = result.CreatedAt;
        RecoveryCode = result.RecoveryCode;
        IsDone = true;
    }, busyMessage: "Comprobando la contraseña y generando el código…");

    // ─── Código nuevo ────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsForm))]
    public partial bool IsDone { get; set; }

    public bool IsForm => !IsDone;

    [ObservableProperty]
    public partial string RecoveryCode { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FinishCommand))]
    public partial bool Saved { get; set; }

    /// <summary>No se cierra mientras se genera ni con el código nuevo sin confirmar.</summary>
    public bool CanClose => !IsBusy && (!IsDone || Saved);

    /// <summary>Se deja de referenciar el código (aquí y en el TextBox) para que el recolector lo descarte.</summary>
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
        Password = "";
        _onClose();
    }
}
