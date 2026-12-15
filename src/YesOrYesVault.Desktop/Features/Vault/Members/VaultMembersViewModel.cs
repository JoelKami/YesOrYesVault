using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Organizations;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Members;

/// <summary>
/// Miembros de una bóveda compartida (solo admins). Los candidatos son los miembros de la org.
/// Agregar = sellar la clave actual para el nuevo miembro.
/// Quitar = rotar la clave y volver a cifrar todo el contenido.
/// </summary>
public partial class VaultMembersViewModel : ViewModelBase
{
    private readonly VaultService _vaults;
    private readonly OrganizationService _organizations;
    private readonly VaultSession _session;
    private readonly string _orgId;
    private readonly string _vaultId;
    private readonly Action _onBack;

    public VaultMembersViewModel(
        VaultService vaults, OrganizationService organizations, VaultSession session,
        string orgId, string vaultId, string vaultName, Action onBack)
    {
        _vaults = vaults;
        _organizations = organizations;
        _session = session;
        _orgId = orgId;
        _vaultId = vaultId;
        _onBack = onBack;
        VaultName = vaultName;
    }

    public string VaultName { get; }

    public ObservableCollection<MemberRow> Rows { get; } = [];

    public Task LoadAsync() => RunAsync(async () =>
    {
        var members = await _organizations.ListMembersAsync(_orgId);
        var vaultMemberIds = (await _vaults.GetMemberUidsAsync(_orgId, _vaultId)).ToHashSet();

        Rows.Clear();
        foreach (var member in members
                     .OrderByDescending(m => vaultMemberIds.Contains(m.Uid))
                     .ThenBy(m => m.NombreCompleto, StringComparer.CurrentCultureIgnoreCase))
        {
            Rows.Add(new MemberRow(member, vaultMemberIds.Contains(member.Uid), member.Uid == _session.Uid, AddAsync, RemoveAsync));
        }
    }, busyMessage: "Cargando miembros…");

    private Task AddAsync(MemberRow row) => RunAsync(async () =>
    {
        await _vaults.AddMemberAsync(_session, _orgId, _vaultId, row.Member);
        row.IsMember = true;
        InfoMessage = $"{row.Member.NombreCompleto} ahora tiene acceso a “{VaultName}”.";
    }, busyMessage: $"Agregando a {row.Member.NombreCompleto}…");

    private Task RemoveAsync(MemberRow row) => RunAsync(async () =>
    {
        await _vaults.RemoveMemberAsync(_session, _orgId, _vaultId, row.Member.Uid);
        row.IsMember = false;
        row.IsConfirmingRemove = false;
        InfoMessage = $"{row.Member.NombreCompleto} fue quitado y la clave de la bóveda se rotó.";
    }, busyMessage: "Rotando la clave y volviendo a cifrar la bóveda…");

    [RelayCommand]
    private void Back() => _onBack();
}

/// <summary>Fila de la lista de miembros. Cada fila tiene sus propios comandos.</summary>
public partial class MemberRow : ObservableObject
{
    private readonly Func<MemberRow, Task> _add;
    private readonly Func<MemberRow, Task> _remove;

    public MemberRow(OrgMember member, bool isMember, bool isSelf,
        Func<MemberRow, Task> add, Func<MemberRow, Task> remove)
    {
        Member = member;
        IsSelf = isSelf;
        _add = add;
        _remove = remove;
        IsMember = isMember;
    }

    public OrgMember Member { get; }

    public bool IsSelf { get; }

    public string Name => IsSelf ? $"{Member.NombreCompleto} (tú)" : Member.NombreCompleto;

    public string Detail =>
        $"{Member.Email} · {(Member.IsAdmin ? "Admin" : "Miembro")}{(Member.Activo ? "" : " · inactivo")}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAdd), nameof(CanRemove), nameof(Status))]
    public partial bool IsMember { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoveText))]
    public partial bool IsConfirmingRemove { get; set; }

    public bool CanAdd => !IsMember && Member.Activo;

    public bool CanRemove => IsMember && !IsSelf;

    public string Status => IsMember ? "✓ Con acceso" : "";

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
