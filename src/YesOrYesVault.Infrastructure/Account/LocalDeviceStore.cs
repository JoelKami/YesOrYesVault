using System.Text.Json;

namespace YesOrYesVault.Infrastructure.Account;

/// <summary>Qué equipo es este para cada usuario: su deviceId y el nombre de su llave de Windows Hello.</summary>
public sealed record LocalDevice(string DeviceId, string KeyName);

/// <summary>
/// Guarda en %LOCALAPPDATA%\YesOrYesVault\dispositivos.json qué deviceId corresponde a
/// cada usuario en esta PC. No contiene secretos: sin el TPM, la huella y la contraseña
/// estos datos no sirven para nada.
/// </summary>
public sealed class LocalDeviceStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;

    public LocalDeviceStore(string? baseDirectory = null)
    {
        string dir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YesOrYesVault");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "dispositivos.json");
    }

    public LocalDevice? Get(string uid) => Load().GetValueOrDefault(uid);

    public void Save(string uid, LocalDevice device)
    {
        var all = Load();
        all[uid] = device;
        File.WriteAllText(_path, JsonSerializer.Serialize(all, JsonOptions));
    }

    public void Remove(string uid)
    {
        var all = Load();
        if (all.Remove(uid)) File.WriteAllText(_path, JsonSerializer.Serialize(all, JsonOptions));
    }

    private Dictionary<string, LocalDevice> Load()
    {
        if (!File.Exists(_path)) return new();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, LocalDevice>>(File.ReadAllText(_path)) ?? new();
        }
        catch (JsonException)
        {
            return new(); // archivo dañado: se trata como "equipo no registrado"
        }
    }
}
