using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using YesOrYesVault.Desktop.Composition;
using YesOrYesVault.Desktop.Navigation;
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
            var window = new MainWindow
            {
                DataContext = Services.GetRequiredService<ShellViewModel>()
            };
            desktop.MainWindow = window;

            Services.GetRequiredService<ClipboardService>().Attach(window);
            Services.GetRequiredService<DialogService>().Attach(window);

            Services.GetRequiredService<INavigator>().GoToLogin();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
