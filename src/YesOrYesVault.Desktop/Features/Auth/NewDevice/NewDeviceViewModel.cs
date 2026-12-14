using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Auth.NewDevice;

/// <summary>
/// Se llega aquí después de un login correcto en un equipo no registrado (o revocado):
/// la contraseña ya se validó, solo falta el código de recuperación.
/// </summary>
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
        _nav.GoToLoginResult(result, Email);
    }, busyMessage: "Registrando este equipo… Windows pedirá la huella dos veces.");

    [RelayCommand]
    private void Cancel()
    {
        _account.Cancel(_context);
        _nav.GoToLogin();
    }
}
