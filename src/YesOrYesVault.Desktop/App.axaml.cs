using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using YesOrYesVault.Core.Abstractions;
using YesOrYesVault.Desktop.ViewModels;
using YesOrYesVault.Desktop.Views;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Firebase;
using YesOrYesVault.Infrastructure.Firestore;
using YesOrYesVault.Infrastructure.Hardware;

namespace YesOrYesVault.Desktop;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Services = ConfigureServices();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = Services.GetRequiredService<MainWindowViewModel>()
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        // Firebase
        services.AddSingleton(FirebaseOptions.Default);
        services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(30) });
        services.AddSingleton<FirebaseAuthClient>();
        services.AddSingleton<IFirebaseTokenProvider>(sp => sp.GetRequiredService<FirebaseAuthClient>());
        services.AddSingleton<FirestoreClient>();

        // Equipo
        services.AddSingleton<IHardwareKeyProvider, WindowsHelloKeyProvider>();
        services.AddSingleton(_ => new LocalDeviceStore());

        // Flujos de cuenta
        services.AddSingleton<AccountService>();

        // UI
        services.AddSingleton<MainWindowViewModel>();

        return services.BuildServiceProvider();
    }
}
