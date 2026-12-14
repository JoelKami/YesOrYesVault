using Avalonia.Controls;
using Avalonia.Controls.Templates;
using YesOrYesVault.Desktop.ViewModels;
using YesOrYesVault.Desktop.Views;

namespace YesOrYesVault.Desktop;

/// <summary>
/// Decide qué vista mostrar para cada ViewModel. Mapeo explícito (sin reflexión):
/// cuando agreguemos una pantalla nueva, se registra aquí.
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    private static readonly Dictionary<Type, Func<Control>> Views = new()
    {
        [typeof(LoginViewModel)] = () => new LoginView(),
        [typeof(RegisterViewModel)] = () => new RegisterView(),
        [typeof(CompleteRegistrationViewModel)] = () => new CompleteRegistrationView(),
        [typeof(RecoveryCodeViewModel)] = () => new RecoveryCodeView(),
        [typeof(NewDeviceViewModel)] = () => new NewDeviceView(),
        [typeof(PendingApprovalViewModel)] = () => new PendingApprovalView(),
        [typeof(HomeViewModel)] = () => new HomeView(),
    };

    public Control? Build(object? param) =>
        param is not null && Views.TryGetValue(param.GetType(), out var create)
            ? create()
            : new TextBlock { Text = $"Vista no encontrada para {param?.GetType().Name}" };

    public bool Match(object? data) => data is ViewModelBase;
}
