using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;

namespace YesOrYesVault.Desktop.Features.Admin.Users;

/// <summary>
/// Usuarios de la empresa (solo admins): activar a los nuevos, desactivar y cambiar rol.
/// Un usuario desactivado conserva sus sobres, pero las reglas de Firestore le bloquean todo.
/// </summary>
public partial class CompanyUsersViewModel : ViewModelBase
{
    private readonly CompanyDirectory _directory;
    private readonly VaultSession _session;

    public CompanyUsersViewModel(CompanyDirectory directory, VaultSession session)
    {
        _directory = directory;
        _session = session;
    }

    public string Domain => _session.Domain;

    public ObservableCollection<UserRow> Rows { get; } = [];

    public Task LoadAsync() => RunAsync(async () =>
    {
        var users = await _directory.ListUsersAsync(_session);

        Rows.Clear();
        foreach (var user in users.OrderBy(u => u.Activo).ThenBy(u => u.NombreCompleto, StringComparer.CurrentCultureIgnoreCase))
            Rows.Add(new UserRow(user, user.Uid == _session.Uid, ToggleActiveAsync, ToggleRoleAsync));
    }, busyMessage: "Cargando usuarios…");

    [RelayCommand]
    private Task Refresh() => LoadAsync();

    private Task ToggleActiveAsync(UserRow row) => RunAsync(async () =>
    {
        bool activo = !row.Activo;
        await _directory.SetActiveAsync(_session, row.Uid, activo);
        row.Activo = activo;
        InfoMessage = activo ? $"{row.Name} fue activado." : $"{row.Name} fue desactivado.";
    });

    private Task ToggleRoleAsync(UserRow row) => RunAsync(async () =>
    {
        string rol = row.IsAdmin ? "MEMBER" : "ADMIN";
        await _directory.SetRoleAsync(_session, row.Uid, rol);
        row.Rol = rol;
        InfoMessage = $"{row.Name} ahora es {(rol == "ADMIN" ? "administrador" : "miembro")}.";
    });
}

/// <summary>Fila de la lista de usuarios. Cada fila tiene sus propios comandos.</summary>
public partial class UserRow : ObservableObject
{
    private readonly Func<UserRow, Task> _toggleActive;
    private readonly Func<UserRow, Task> _toggleRole;

    public UserRow(CompanyUser user, bool isSelf, Func<UserRow, Task> toggleActive, Func<UserRow, Task> toggleRole)
    {
        Uid = user.Uid;
        Email = user.Email;
        IsSelf = isSelf;
        _toggleActive = toggleActive;
        _toggleRole = toggleRole;
        Activo = user.Activo;
        Rol = user.Rol;
        Name = isSelf ? $"{user.NombreCompleto} (tú)" : user.NombreCompleto;
    }

    public string Uid { get; }
    public string Email { get; }
    public string Name { get; }
    public bool IsSelf { get; }

    /// <summary>Las reglas no permiten que un admin se modifique a sí mismo.</summary>
    public bool CanEdit => !IsSelf;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(ToggleActiveText))]
    public partial bool Activo { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdmin), nameof(RoleText), nameof(ToggleRoleText))]
    public partial string Rol { get; set; }

    public bool IsAdmin => Rol == "ADMIN";

    public string StatusText => Activo ? "✓ Activo" : "⏳ Pendiente";
    public string RoleText => IsAdmin ? "Administrador" : "Miembro";
    public string ToggleActiveText => Activo ? "Desactivar" : "Activar";
    public string ToggleRoleText => IsAdmin ? "Quitar admin" : "Hacer admin";

    [RelayCommand]
    private Task ToggleActive() => _toggleActive(this);

    [RelayCommand]
    private Task ToggleRole() => _toggleRole(this);
}
