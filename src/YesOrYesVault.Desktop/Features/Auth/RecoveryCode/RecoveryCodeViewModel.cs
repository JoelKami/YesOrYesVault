using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Auth.RecoveryCode;

/// <summary>
/// Muestra el código de recuperación una sola vez, justo después del registro.
/// Al salir de esta pantalla el código se suelta (deja de estar referenciado en la app) y,
/// si se sale cerrando la ventana, también se borran las llaves de la sesión.
/// </summary>
public partial class RecoveryCodeViewModel : ViewModelBase, ISessionPage
{
    private readonly AccountService _account;
    private readonly INavigator _nav;
    private readonly VaultSession _session;

    public RecoveryCodeViewModel(AccountService account, INavigator nav, VaultSession session, string recoveryCode)
    {
        _account = account;
        _nav = nav;
        _session = session;
        RecoveryCode = recoveryCode;
    }

    [ObservableProperty]
    public partial string RecoveryCode { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand))]
    public partial bool Saved { get; set; }

    /// <summary>La sesión pasa al workspace (que se encarga de ella); el código ya no se necesita.</summary>
    [RelayCommand(CanExecute = nameof(Saved))]
    private void Continue()
    {
        ForgetRecoveryCode();
        _nav.GoToHome(_session);
    }

    /// <summary>Se llama al cerrar la ventana estando en esta pantalla.</summary>
    public void EndSession()
    {
        ForgetRecoveryCode();
        _account.SignOut(_session);
    }

    /// <summary>
    /// Los string de .NET no se pueden sobrescribir con ceros; lo posible es dejar de referenciarlo
    /// (aquí y en el TextBox, vía binding) para que el recolector de basura lo descarte.
    /// </summary>
    private void ForgetRecoveryCode() => RecoveryCode = string.Empty;
}
