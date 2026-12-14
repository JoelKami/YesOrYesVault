using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Auth.CompleteRegistration;

/// <summary>Paso 2 del registro: espera la verificación del correo y genera llaves + registro con Windows Hello.</summary>
public partial class CompleteRegistrationViewModel : ViewModelBase
{
    private readonly AccountService _account;
    private readonly INavigator _nav;
    private readonly AccountContext _context;

    public CompleteRegistrationViewModel(
        AccountService account, INavigator nav, AccountContext context, string? nombreCompleto)
    {
        _account = account;
        _nav = nav;
        _context = context;
        NombreCompleto = nombreCompleto ?? "";
    }

    public string Email => _context.Email;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand))]
    public partial string NombreCompleto { get; set; }

    private bool CanContinue() => !string.IsNullOrWhiteSpace(NombreCompleto);

    [RelayCommand(CanExecute = nameof(CanContinue))]
    private Task ContinueAsync() => RunAsync(async () =>
    {
        var (session, recoveryCode) = await _account.CompleteRegistrationAsync(_context, NombreCompleto);
        _nav.GoToRecoveryCode(session, recoveryCode);
    }, busyMessage: "Generando llaves… Windows pedirá la huella dos veces.");

    [RelayCommand]
    private Task ResendAsync() => RunAsync(async () =>
    {
        await _account.ResendVerificationAsync();
        InfoMessage = $"Correo reenviado a {Email}.";
    });

    [RelayCommand]
    private void Cancel()
    {
        _account.Cancel(_context);
        _nav.GoToLogin();
    }
}
