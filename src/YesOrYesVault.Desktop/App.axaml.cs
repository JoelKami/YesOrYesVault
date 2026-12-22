using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using YesOrYesVault.Desktop.Composition;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Desktop.Shell;

namespace YesOrYesVault.Desktop;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Services = ServiceRegistration.Build();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var shell = Services.GetRequiredService<ShellViewModel>();
            var clipboard = Services.GetRequiredService<ClipboardService>();

            var window = new MainWindow { DataContext = shell };
            desktop.MainWindow = window;

            clipboard.Attach(window);
            Services.GetRequiredService<DialogService>().Attach(window);
            Services.GetRequiredService<FileDialogService>().Attach(window);

            // Cerrar la ventana equivale a cerrar sesión: se borran las llaves de la memoria y,
            // si quedó una contraseña copiada pendiente de borrar, se borra del portapapeles.
            // Se hace en Closing (no en Exit) porque aún existe la ventana que posee el portapapeles.
            window.Closing += (_, _) =>
            {
                clipboard.ClearNowIfPending();
                (shell.CurrentPage as ISessionPage)?.EndSession();
            };

            Services.GetRequiredService<INavigator>().GoToLogin();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
