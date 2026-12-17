using System.Reflection;

namespace YesOrYesVault.Desktop.Shared;

/// <summary>Datos de la app que se leen del ensamblado (la versión se define en el .csproj).</summary>
public static class AppInfo
{
    /// <summary>Versión para mostrar, p. ej. "v0.3.0".</summary>
    public static string Version { get; } = "v" + ReadVersion();

    private static string ReadVersion()
    {
        var assembly = typeof(AppInfo).Assembly;
        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        // Si se cuela un "+hash" (p. ej. compilado con otra configuración), se recorta
        if (!string.IsNullOrEmpty(informational))
            return informational.Split('+')[0];

        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}