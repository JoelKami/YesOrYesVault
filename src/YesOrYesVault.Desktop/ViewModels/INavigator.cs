using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.ViewModels;

/// <summary>Cambia la pantalla actual. Lo implementa MainWindowViewModel.</summary>
public interface INavigator
{
    void GoToLogin(string? info = null);
    void GoToRegister();
    void GoToCompleteRegistration(AccountContext context, string? nombreCompleto);
    void GoToRecoveryCode(VaultSession session, string recoveryCode);
    void GoToNewDevice(AccountContext context);
    void GoToPendingApproval(string email);
    void GoToHome(VaultSession session);
}
