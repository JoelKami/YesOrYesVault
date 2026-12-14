using CommunityToolkit.Mvvm.Input;

namespace YesOrYesVault.Desktop.ViewModels;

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
