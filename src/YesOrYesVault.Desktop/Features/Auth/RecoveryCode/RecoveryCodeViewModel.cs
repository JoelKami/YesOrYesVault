using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Auth.RecoveryCode;

/// <summary>Muestra el código de recuperación una sola vez, justo después del registro.</summary>
public partial class RecoveryCodeViewModel : ViewModelBase
{
    private readonly INavigator _nav;
    private readonly VaultSession _session;

    public RecoveryCodeViewModel(INavigator nav, VaultSession session, string recoveryCode)
    {
        _nav = nav;
        _session = session;
        RecoveryCode = recoveryCode;
    }

    public string RecoveryCode { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand))]
    public partial bool Saved { get; set; }

    [RelayCommand(CanExecute = nameof(Saved))]
    private void Continue() => _nav.GoToHome(_session);
}
