using Microsoft.Extensions.DependencyInjection;
using YesOrYesVault.Core.Abstractions;
using YesOrYesVault.Desktop.Navigation;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Desktop.Shell;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Backup;
using YesOrYesVault.Infrastructure.Firebase;
using YesOrYesVault.Infrastructure.Firestore;
using YesOrYesVault.Infrastructure.Hardware;
using YesOrYesVault.Infrastructure.Organizations;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Composition;

/// <summary>Registro de dependencias de la app. Los servicios nuevos se agregan aquí.</summary>
public static class ServiceRegistration
{
    public static ServiceProvider Build()
    {
        var services = new ServiceCollection();

        AddFirebase(services);
        AddDevice(services);

        services.AddSingleton<AccountService>();
        services.AddSingleton<ProfileService>();
        services.AddSingleton<VaultService>();
        services.AddSingleton<OrganizationService>();
        services.AddSingleton<BackupService>();
        services.AddSingleton<ClipboardService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<FileDialogService>();

        // Shell y navegación
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<INavigator, Navigator>();

        return services.BuildServiceProvider();
    }

    private static void AddFirebase(IServiceCollection services)
    {
        services.AddSingleton(FirebaseOptions.Default);
        services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(30) });
        services.AddSingleton<FirebaseAuthClient>();
        services.AddSingleton<IFirebaseTokenProvider>(sp => sp.GetRequiredService<FirebaseAuthClient>());
        services.AddSingleton<FirestoreClient>();
    }

    private static void AddDevice(IServiceCollection services)
    {
        services.AddSingleton<IHardwareKeyProvider, WindowsHelloKeyProvider>();
        services.AddSingleton(_ => new LocalDeviceStore());
        services.AddSingleton(_ => new LocalPreferencesStore());
    }
}
