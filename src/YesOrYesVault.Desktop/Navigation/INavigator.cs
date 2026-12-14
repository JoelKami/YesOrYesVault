using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Navigation;

/// <summary>
/// Cambio de pantalla. Los ViewModels dependen de esta interfaz, no de la ventana,
/// así que no se conocen entre sí ni saben cómo se muestran.
/// </summary>
public interface INavigator
{
    void GoToLogin(string? info = null);
    void GoToRegister();
    void GoToRecoveryLogin();
    void GoToCompleteRegistration(AccountContext context, string? nombreCompleto);
    void GoToRecoveryCode(VaultSession session, string recoveryCode);
    void GoToNewDevice(AccountContext context);
    void GoToPendingApproval(string email);
    void GoToHome(VaultSession session);

    /// <summary>Navega según el resultado de un inicio de sesión (con huella o con código).</summary>
    void GoToLoginResult(LoginResult result, string email);
}
