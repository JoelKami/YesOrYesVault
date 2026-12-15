using System.Text.Json;

namespace YesOrYesVault.Infrastructure.Account;

/// <summary>
/// Preferencias locales por usuario en %LOCALAPPDATA%\YesOrYesVault\preferencias.json
/// (por ahora, la última organización abierta). No contiene datos sensibles.
/// </summary>
public sealed class LocalPreferencesStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;

    public LocalPreferencesStore(string? baseDirectory = null)
    {
        string dir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YesOrYesVault");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "preferencias.json");
    }

    public string? GetLastOrgId(string uid) => Load().GetValueOrDefault(uid)?.LastOrgId;

    public void SetLastOrgId(string uid, string? orgId)
    {
        var all = Load();
        all[uid] = new UserPreferences(orgId);
        File.WriteAllText(_path, JsonSerializer.Serialize(all, JsonOptions));
    }

    private Dictionary<string, UserPreferences> Load()
    {
        if (!File.Exists(_path)) return new();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, UserPreferences>>(File.ReadAllText(_path)) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    private sealed record UserPreferences(string? LastOrgId);
}
