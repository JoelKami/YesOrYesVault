using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Members;

/// <summary>
/// Administración de miembros de una bóveda compartida (solo admins).
/// Agregar = sellar la clave actual para el nuevo miembro.
/// Quitar = rotar la clave y volver a cifrar todo el contenido.
/// </summary>
public partial class VaultMembersViewModel : ViewModelBase
{
    private readonly VaultService _vaults;
    private readonly CompanyDirectory _directory;
    private readonly VaultSession _session;
    private readonly string _vaultId;
    private readonly Action _onBack;

    public VaultMembersViewModel(
        VaultService vaults, CompanyDirectory directory, VaultSession session,
        string vaultId, string vaultName, Action onBack)
    {
        _vaults = vaults;
        _directory = directory;
        _session = session;
        _vaultId = vaultId;
        _onBack = onBack;
        VaultName = vaultName;
    }

    public string VaultName { get; }

    public ObservableCollection<MemberRow> Rows { get; } = [];

    public Task LoadAsync() => RunAsync(async () =>
    {
        var users = await _directory.ListUsersAsync(_session);
        var memberIds = (await _vaults.GetMemberUidsAsync(_session, _vaultId)).ToHashSet();

        Rows.Clear();
        foreach (var user in users
                     .OrderByDescending(u => memberIds.Contains(u.Uid))
                     .ThenBy(u => u.NombreCompleto, StringComparer.CurrentCultureIgnoreCase))
        {
            Rows.Add(new MemberRow(user, memberIds.Contains(user.Uid), user.Uid == _session.Uid, AddAsync, RemoveAsync));
        }
    }, busyMessage: "Cargando usuarios…");

    private Task AddAsync(MemberRow row) => RunAsync(async () =>
    {
        await _vaults.AddMemberAsync(_session, _vaultId, row.User);
        row.IsMember = true;
        InfoMessage = $"{row.Name} ahora es miembro de “{VaultName}”.";
    }, busyMessage: $"Agregando a {row.Name}…");

    private Task RemoveAsync(MemberRow row) => RunAsync(async () =>
    {
        await _vaults.RemoveMemberAsync(_session, _vaultId, row.User.Uid);
        row.IsMember = false;
        row.IsConfirmingRemove = false;
        InfoMessage = $"{row.Name} fue quitado y la clave de la bóveda se rotó.";
    }, busyMessage: "Rotando la clave y volviendo a cifrar la bóveda…");

    [RelayCommand]
    private void Back() => _onBack();
}

/// <summary>Fila de la lista de miembros. Cada fila tiene sus propios comandos.</summary>
public partial class MemberRow : ObservableObject
{
    private readonly Func<MemberRow, Task> _add;
    private readonly Func<MemberRow, Task> _remove;

    public MemberRow(CompanyUser user, bool isMember, bool isSelf,
        Func<MemberRow, Task> add, Func<MemberRow, Task> remove)
    {
        User = user;
        IsSelf = isSelf;
        _add = add;
        _remove = remove;
        IsMember = isMember;
    }

    public CompanyUser User { get; }

    public bool IsSelf { get; }

    public string Name => IsSelf ? $"{User.NombreCompleto} (tú)" : User.NombreCompleto;

    public string Detail =>
        $"{User.Email} · {(User.IsAdmin ? "Admin" : "Miembro")}{(User.Activo ? "" : " · pendiente de activar")}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAdd), nameof(CanRemove), nameof(Status))]
    public partial bool IsMember { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoveText))]
    public partial bool IsConfirmingRemove { get; set; }

    public bool CanAdd => !IsMember && User.Activo;

    public bool CanRemove => IsMember && !IsSelf;

    public string Status => IsMember ? "✓ Miembro" : "";

    public string RemoveText => IsConfirmingRemove ? "¿Seguro? Se rotará la clave" : "Quitar";

    [RelayCommand]
    private Task Add() => _add(this);

    [RelayCommand]
    private async Task Remove()
    {
        if (!IsConfirmingRemove)
        {
            IsConfirmingRemove = true; // primer clic: pide confirmación
            return;
        }
        await _remove(this);
    }
}
