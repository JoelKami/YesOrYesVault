using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Vault.Home;

/// <summary>Pantalla temporal tras desbloquear. Aquí se integrará la bóveda personal.</summary>
public partial class HomeViewModel : ViewModelBase
{
    private readonly AccountService _account;
    private readonly INavigator _nav;
    private readonly VaultSession _session;

    public HomeViewModel(AccountService account, INavigator nav, VaultSession session)
    {
        _account = account;
        _nav = nav;
        _session = session;
    }

    public string Greeting => $"Hola, {_session.NombreCompleto}";

    public string Details =>
        $"{_session.Email} · {(_session.IsAdmin ? "Administrador" : "Miembro")} de {_session.Domain}";

    [RelayCommand]
    private void SignOut()
    {
        _account.SignOut(_session);
        _nav.GoToLogin("Sesión cerrada. La llave privada se borró de la memoria.");
    }
}
