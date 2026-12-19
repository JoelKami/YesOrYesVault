using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Profile;

/// <summary>
/// Diálogo con los equipos que pueden desbloquear la cuenta con huella. Quitar uno borra su copia
/// cifrada de la llave privada (se confirma con un segundo clic). Este equipo no se puede quitar.
/// </summary>
public partial class DevicesViewModel : ViewModelBase
{
    private readonly ProfileService _profiles;
    private readonly VaultSession _session;
    private readonly Action<int> _onChanged;
    private readonly Action _onClose;

    public DevicesViewModel(ProfileService profiles, VaultSession session, Action<int> onChanged, Action onClose)
    {
        _profiles = profiles;
        _session = session;
        _onChanged = onChanged;
        _onClose = onClose;
    }

    public ObservableCollection<DeviceRow> Devices { get; } = [];

    public bool HasOtherDevices => Devices.Any(d => !d.IsCurrent);

    public Task LoadAsync() => RunAsync(async () =>
    {
        Devices.Clear();
        foreach (var device in await _profiles.ListDevicesAsync(_session))
            Devices.Add(new DeviceRow(device, RemoveAsync));

        OnPropertyChanged(nameof(HasOtherDevices));
        _onChanged(Devices.Count);
    }, busyMessage: "Cargando equipos…");

    /// <summary>Primer clic: pide confirmación en esa fila. Segundo clic: quita el equipo.</summary>
    private Task RemoveAsync(DeviceRow row)
    {
        if (row.IsCurrent) return Task.CompletedTask;

        if (!row.IsConfirming)
        {
            foreach (var other in Devices) other.IsConfirming = false;
            row.IsConfirming = true;
            return Task.CompletedTask;
        }

        return RunAsync(async () =>
        {
            await _profiles.RevokeDeviceAsync(_session, row.Device.Id);
            Devices.Remove(row);
            OnPropertyChanged(nameof(HasOtherDevices));
            _onChanged(Devices.Count);
            InfoMessage = $"“{row.Name}” ya no tiene acceso. Para volver a usarlo se necesita el código de recuperación.";
        }, busyMessage: $"Quitando “{row.Name}”…");
    }

    [RelayCommand]
    private void Close() => _onClose();
}

/// <summary>Fila de la lista de equipos.</summary>
public partial class DeviceRow : ObservableObject
{
    private readonly Func<DeviceRow, Task> _remove;

    public DeviceRow(UserDevice device, Func<DeviceRow, Task> remove)
    {
        Device = device;
        _remove = remove;
    }

    public UserDevice Device { get; }

    public string Name => Device.Name;

    public bool IsCurrent => Device.IsCurrent;

    public string RegisteredText => Device.RegisteredAt is { } date
        ? $"Registrado el {date.ToLocalTime():dd/MM/yyyy HH:mm}"
        : "Fecha de registro desconocida";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoveText))]
    public partial bool IsConfirming { get; set; }

    public string RemoveText => IsConfirming ? "¿Seguro? Quitar" : "Quitar";

    [RelayCommand]
    private Task Remove() => _remove(this);
}
