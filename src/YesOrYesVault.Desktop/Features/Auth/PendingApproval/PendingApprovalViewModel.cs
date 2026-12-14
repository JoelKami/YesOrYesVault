using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;

namespace YesOrYesVault.Desktop.Features.Auth.PendingApproval;

/// <summary>Cuenta creada pero todavía no activada por un administrador.</summary>
public partial class PendingApprovalViewModel : ViewModelBase
{
    private readonly INavigator _nav;

    public PendingApprovalViewModel(INavigator nav, string email)
    {
        _nav = nav;
        Email = email;
    }

    public string Email { get; }

    [RelayCommand]
    private void Back() => _nav.GoToLogin();
}
