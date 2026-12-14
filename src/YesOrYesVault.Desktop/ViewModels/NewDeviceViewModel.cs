using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.ViewModels;

/// <summary>Este equipo no está registrado: se usa el código de recuperación para darlo de alta.</summary>
public partial class NewDeviceViewModel : ViewModelBase
{
    private readonly AccountService _account;
    private readonly INavigator _nav;
    private readonly AccountContext _context;

    public NewDeviceViewModel(AccountService account, INavigator nav, AccountContext context)
    {
        _account = account;
        _nav = nav;
        _context = context;
        RecoveryCode = "";
    }

    public string Email => _context.Email;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RegisterDeviceCommand))]
    public partial string RecoveryCode { get; set; }

    private bool CanRegister() => RecoveryCode.Replace("-", "").Replace(" ", "").Length >= 32;

    [RelayCommand(CanExecute = nameof(CanRegister))]
    private Task RegisterDeviceAsync() => RunAsync(async () =>
    {
        var result = await _account.RecoverOnThisDeviceAsync(_context, RecoveryCode);
        RecoveryCode = "";

        if (result.Status == LoginStatus.Unlocked) _nav.GoToHome(result.Session!);
        else _nav.GoToPendingApproval(Email);
    }, busyMessage: "Registrando este equipo… Windows te pedirá la huella dos veces.");

    [RelayCommand]
    private void Cancel()
    {
        _account.Cancel(_context);
        _nav.GoToLogin();
    }
}
