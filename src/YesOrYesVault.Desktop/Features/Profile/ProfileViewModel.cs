using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Organizations;

namespace YesOrYesVault.Desktop.Features.Profile;

/// <summary>
/// Perfil del usuario: nombre (editable), correo, seguridad y organizaciones.
/// Cambiar la contraseña maestra, ver los dispositivos y generar un código de recuperación nuevo
/// se abren en diálogos.
/// Respaldos: exportar la bóveda personal (diálogo) y abrir un respaldo (visor), ambos los
/// resuelve el espacio de trabajo vía <c>onExport</c> y <c>onOpenBackup</c>.
/// Cerrar sesión se queda solo en la barra lateral.
/// </summary>
public partial class ProfileViewModel : ViewModelBase
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-MX");

    private readonly ProfileService _profiles;
    private readonly AccountService _account;
    private readonly DialogService _dialogs;
    private readonly VaultSession _session;
    private readonly IReadOnlyList<OrgSummary> _organizations;
    private readonly Action _onNameChanged;
    private readonly Func<Task> _onExport;
    private readonly Func<Task> _onOpenBackup;

    public ProfileViewModel(
        ProfileService profiles, AccountService account, DialogService dialogs, VaultSession session, IReadOnlyList<OrgSummary> organizations,
        Action onNameChanged, Func<Task> onExport, Func<Task> onOpenBackup)
    {
        _profiles = profiles;
        _account = account;
        _dialogs = dialogs;
        _session = session;
        _organizations = organizations;
        _onNameChanged = onNameChanged;
        _onExport = onExport;
        _onOpenBackup = onOpenBackup;

        Name = session.NombreCompleto;
        EditableName = Name;
        DevicesText = "…";
        RecoveryText = "Para entrar si pierdes tu equipo (o es uno nuevo)";
        Organizations = organizations
            .Select(o => new ProfileOrgRow(o.Name, o.IsCreatedBy(session.Uid) ? $"{o.RoleLabel} · la creaste" : o.RoleLabel))
            .ToList();
    }

    public Task LoadAsync() => RunAsync(async () =>
    {
        var profile = await _profiles.GetProfileAsync(_session);
        if (profile.RegisteredAt is { } date)
            MemberSince = $"Cuenta creada en {date.ToLocalTime().ToString("MMMM 'de' yyyy", Spanish)}";

        SetDeviceCount(await _profiles.CountDevicesAsync(_session));
        SetRecoveryDate(await _profiles.GetRecoveryCreatedAtAsync(_session));
    });

    // ─── Encabezado ──────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Initials))]
    [NotifyCanExecuteChangedFor(nameof(SaveNameCommand))]
    public partial string Name { get; set; }

    public string Email => _session.Email;

    /// <summary>Hasta dos iniciales: "Joel Mancilla" → "JM".</summary>
    public string Initials
    {
        get
        {
            var parts = Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length switch
            {
                0 => "?",
                1 => parts[0][..1].ToUpper(Spanish),
                _ => (parts[0][..1] + parts[^1][..1]).ToUpper(Spanish)
            };
        }
    }

    [ObservableProperty]
    public partial string? MemberSince { get; set; }

    // ─── Nombre ──────────────────────────────────────────────────────────────

    public int MaxNameLength => ProfileService.MaxNameLength;

    [ObservableProperty]
    public partial bool IsEditingName { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveNameCommand))]
    public partial string EditableName { get; set; }

    [RelayCommand]
    private void StartEditName()
    {
        EditableName = Name;
        IsEditingName = true;
    }

    [RelayCommand]
    private void CancelEditName()
    {
        EditableName = Name;
        IsEditingName = false;
    }

    private bool CanSaveName()
    {
        string name = EditableName.Trim();
        return name.Length > 0 && name.Length <= MaxNameLength && name != Name;
    }

    [RelayCommand(CanExecute = nameof(CanSaveName))]
    private Task SaveNameAsync() => RunAsync(async () =>
    {
        Name = await _profiles.RenameAsync(_session, EditableName, _organizations.Select(o => o.Id));
        EditableName = Name;
        IsEditingName = false;
        _onNameChanged();
        InfoMessage = _organizations.Count > 0
            ? "Nombre actualizado, también en tus organizaciones."
            : "Nombre actualizado.";
    }, busyMessage: "Guardando el nombre…");

    // ─── Este equipo y organizaciones ────────────────────────────────────────

    public string DeviceName => Environment.MachineName;

    [ObservableProperty]
    public partial string DevicesText { get; set; }

    private void SetDeviceCount(int count) =>
        DevicesText = count == 1 ? "1 equipo con acceso" : $"{count} equipos con acceso";

    // ─── Código de recuperación ──────────────────────────────────────────────

    [ObservableProperty]
    public partial string RecoveryText { get; set; }

    private void SetRecoveryDate(DateTimeOffset? date)
    {
        if (date is { } d) RecoveryText = $"Generado el {d.ToLocalTime():dd/MM/yyyy}";
    }

    /// <summary>Código nuevo en un diálogo; el anterior deja de servir al guardarse.</summary>
    [RelayCommand]
    private async Task RegenerateRecoveryCodeAsync()
    {
        var regenerate = new RegenerateRecoveryCodeViewModel(_account, _session, onClose: _dialogs.CloseCurrent);
        await _dialogs.ShowAsync(regenerate, "Código de recuperación nuevo", width: 520, canClose: () => regenerate.CanClose);

        if (regenerate.CreatedAt is { } createdAt)
        {
            SetRecoveryDate(createdAt);
            InfoMessage = "Código de recuperación nuevo generado. El anterior ya no sirve.";
        }
    }

    /// <summary>
    /// Cambio de contraseña maestra en un diálogo. Al terminar, los demás equipos ya no tienen acceso,
    /// así que el conteo se actualiza.
    /// </summary>
    [RelayCommand]
    private async Task ChangeMasterPasswordAsync()
    {
        var change = new ChangeMasterPasswordViewModel(_account, _session, onClose: _dialogs.CloseCurrent);
        await _dialogs.ShowAsync(change, "Cambiar contraseña maestra", width: 520, canClose: () => change.CanClose);

        if (change.Result is { } result)
        {
            if (result.Completed) SetDeviceCount(1);
            SetRecoveryDate(DateTimeOffset.Now);
            InfoMessage = "Contraseña maestra cambiada.";
        }
    }

    /// <summary>Lista de equipos en un diálogo; al quitar uno se actualiza el conteo de esta pantalla.</summary>
    [RelayCommand]
    private async Task ShowDevicesAsync()
    {
        var devices = new DevicesViewModel(_profiles, _session, onChanged: SetDeviceCount, onClose: _dialogs.CloseCurrent);
        _ = devices.LoadAsync();
        await _dialogs.ShowAsync(devices, "Dispositivos", width: 560);
    }

    // ─── Respaldos ───────────────────────────────────────────────────────────

    [RelayCommand]
    private Task ExportBackupAsync() => _onExport();

    /// <summary>Si el archivo no es un respaldo válido, el error se muestra en esta pantalla.</summary>
    [RelayCommand]
    private Task OpenBackupAsync() => RunAsync(_onOpenBackup);

    public IReadOnlyList<ProfileOrgRow> Organizations { get; }

    public bool HasOrganizations => Organizations.Count > 0;
}

/// <summary>Fila de la lista de organizaciones del perfil.</summary>
public sealed record ProfileOrgRow(string Name, string Role);
