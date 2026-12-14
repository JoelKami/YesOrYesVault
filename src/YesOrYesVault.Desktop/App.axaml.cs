using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using YesOrYesVault.Desktop.Composition;
using YesOrYesVault.Desktop.Navigation;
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
            desktop.MainWindow = new MainWindow
            {
                DataContext = Services.GetRequiredService<ShellViewModel>()
            };

            Services.GetRequiredService<INavigator>().GoToLogin();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
