using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Organizations;

namespace YesOrYesVault.Desktop.Features.Organizations.Members;

/// <summary>
/// Miembros de la organización (solo admins): cambiar rol y quitar.
/// Quitar a alguien rota la clave de las bóvedas donde estaba (las que el admin puede abrir).
/// </summary>
public partial class OrgMembersViewModel : ViewModelBase
{
    private readonly OrganizationService _organizations;
    private readonly VaultSession _session;
    private readonly OrgSummary _org;

    public OrgMembersViewModel(OrganizationService organizations, VaultSession session, OrgSummary org)
    {
        _organizations = organizations;
        _session = session;
        _org = org;
    }

    public string OrgName => _org.Name;

    public ObservableCollection<OrgMemberRow> Rows { get; } = [];

    public Task LoadAsync() => RunAsync(async () =>
    {
        var members = await _organizations.ListMembersAsync(_org.Id);

        Rows.Clear();
        foreach (var member in members)
            Rows.Add(new OrgMemberRow(member, member.Uid == _session.Uid, _org.IsCreatedBy(member.Uid), ToggleRoleAsync, RemoveAsync));
    }, busyMessage: "Cargando miembros…");

    [RelayCommand]
    private Task Refresh() => LoadAsync();

    private Task ToggleRoleAsync(OrgMemberRow row) => RunAsync(async () =>
    {
        string rol = row.IsAdmin ? OrgRoles.Member : OrgRoles.Admin;
        await _organizations.SetRoleAsync(_session, _org.Id, row.Member.Uid, rol);
        row.Rol = rol;
        InfoMessage = $"{row.Member.NombreCompleto} ahora es {(rol == OrgRoles.Admin ? "administrador" : "miembro")}.";
    });

    private Task RemoveAsync(OrgMemberRow row) => RunAsync(async () =>
    {
        var result = await _organizations.RemoveMemberAsync(_session, _org.Id, row.Member.Uid);
        Rows.Remove(row);
        InfoMessage = result.RotatedVaults > 0
            ? $"{row.Member.NombreCompleto} fue quitado de la organización y se rotó la clave de {result.RotatedVaults} bóveda(s)."
            : $"{row.Member.NombreCompleto} fue quitado de la organización.";
    }, busyMessage: "Quitando al miembro y rotando claves…");
}

/// <summary>Fila de la lista de miembros de la organización.</summary>
public partial class OrgMemberRow : ObservableObject
{
    private readonly Func<OrgMemberRow, Task> _toggleRole;
    private readonly Func<OrgMemberRow, Task> _remove;

    public OrgMemberRow(
        OrgMember member, bool isSelf, bool isOrgCreator,
        Func<OrgMemberRow, Task> toggleRole, Func<OrgMemberRow, Task> remove)
    {
        Member = member;
        IsSelf = isSelf;
        IsOrgCreator = isOrgCreator;
        _toggleRole = toggleRole;
        _remove = remove;
        Rol = member.Rol;
    }

    public OrgMember Member { get; }

    public bool IsSelf { get; }

    /// <summary>A quien creó la organización no se le puede quitar ni cambiar el rol.</summary>
    public bool IsOrgCreator { get; }

    public string Name => IsSelf ? $"{Member.NombreCompleto} (tú)" : Member.NombreCompleto;

    public string Email => Member.Email;

    /// <summary>Las reglas no permiten modificarse a uno mismo ni tocar a quien creó la organización.</summary>
    public bool CanEdit => !IsSelf && !IsOrgCreator;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdmin), nameof(RoleText), nameof(ToggleRoleText))]
    public partial string Rol { get; set; }

    public bool IsAdmin => Rol == OrgRoles.Admin;

    public string RoleText => IsOrgCreator ? "Creador" : IsAdmin ? "Administrador" : "Miembro";

    public string ToggleRoleText => IsAdmin ? "Quitar admin" : "Hacer admin";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoveText))]
    public partial bool IsConfirmingRemove { get; set; }

    public string RemoveText => IsConfirmingRemove ? "¿Seguro? Rota sus bóvedas" : "Quitar";

    [RelayCommand]
    private Task ToggleRole() => _toggleRole(this);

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
