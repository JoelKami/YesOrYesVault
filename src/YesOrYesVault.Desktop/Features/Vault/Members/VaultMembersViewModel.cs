using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Organizations;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Members;

/// <summary>
/// Miembros y ajustes de una bóveda compartida (solo admins).
/// Ajustes: renombrar (admins miembros) y eliminar (solo quien la creó o quien creó la org).
/// Miembros: los candidatos son los miembros de la org. Agregar = sellar la clave actual para
/// el nuevo miembro. Quitar = rotar la clave y volver a cifrar todo el contenido.
/// </summary>
public partial class VaultMembersViewModel : ViewModelBase
{
    private readonly VaultService _vaults;
    private readonly OrganizationService _organizations;
    private readonly VaultSession _session;
    private readonly string _orgId;
    private readonly SharedVaultSummary _vault;
    private readonly Action _onBack;
    private readonly Action<string> _onDeleted;

    public VaultMembersViewModel(
        VaultService vaults, OrganizationService organizations, VaultSession session,
        OrgSummary org, SharedVaultSummary vault, string vaultName, Action onBack, Action<string> onDeleted)
    {
        _vaults = vaults;
        _organizations = organizations;
        _session = session;
        _orgId = org.Id;
        _vault = vault;
        _onBack = onBack;
        _onDeleted = onDeleted;

        VaultName = vaultName;
        EditableName = vaultName;
        DeleteConfirmation = "";
        CanDelete = vault.CreatorUid == session.Uid || org.IsCreatedBy(session.Uid);
    }

    private string VaultId => _vault.Id;

    // ─── Ajustes: nombre ─────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial string VaultName { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveNameCommand))]
    public partial string EditableName { get; set; }

    private bool CanSaveName() =>
        !string.IsNullOrWhiteSpace(EditableName) && EditableName.Trim().Length <= 80 && EditableName.Trim() != VaultName;

    [RelayCommand(CanExecute = nameof(CanSaveName))]
    private Task SaveNameAsync() => RunAsync(async () =>
    {
        string newName = EditableName.Trim();
        await _vaults.RenameSharedVaultAsync(_session, _orgId, VaultId, newName);
        VaultName = newName;
        EditableName = newName;
        InfoMessage = "Nombre actualizado.";
    }, busyMessage: "Guardando el nombre…");

    // ─── Ajustes: eliminar ───────────────────────────────────────────────────

    /// <summary>Solo quien creó la bóveda (o quien creó la organización) ve la zona de peligro.</summary>
    public bool CanDelete { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial string DeleteConfirmation { get; set; }

    /// <summary>Para confirmar hay que escribir el nombre exacto de la bóveda.</summary>
    private bool CanConfirmDelete() => CanDelete && DeleteConfirmation.Trim() == VaultName;

    [RelayCommand(CanExecute = nameof(CanConfirmDelete))]
    private Task DeleteAsync() => RunAsync(async () =>
    {
        await _vaults.DeleteSharedVaultAsync(_session, _orgId, VaultId);
        _onDeleted(VaultName);
    }, busyMessage: "Eliminando la bóveda y todo su contenido…");

    // ─── Miembros ────────────────────────────────────────────────────────────

    public ObservableCollection<MemberRow> Rows { get; } = [];

    public Task LoadAsync() => RunAsync(async () =>
    {
        var members = await _organizations.ListMembersAsync(_orgId);
        var vaultMemberIds = (await _vaults.GetMemberUidsAsync(_orgId, VaultId)).ToHashSet();

        Rows.Clear();
        foreach (var member in members
                     .OrderByDescending(m => vaultMemberIds.Contains(m.Uid))
                     .ThenBy(m => m.NombreCompleto, StringComparer.CurrentCultureIgnoreCase))
        {
            Rows.Add(new MemberRow(member, vaultMemberIds.Contains(member.Uid), member.Uid == _session.Uid,
                isVaultCreator: member.Uid == _vault.CreatorUid, AddAsync, RemoveAsync));
        }
    }, busyMessage: "Cargando miembros…");

    private Task AddAsync(MemberRow row) => RunAsync(async () =>
    {
        await _vaults.AddMemberAsync(_session, _orgId, VaultId, row.Member);
        row.IsMember = true;
        InfoMessage = $"{row.Member.NombreCompleto} ahora tiene acceso a “{VaultName}”.";
    }, busyMessage: $"Agregando a {row.Member.NombreCompleto}…");

    private Task RemoveAsync(MemberRow row) => RunAsync(async () =>
    {
        await _vaults.RemoveMemberAsync(_session, _orgId, VaultId, row.Member.Uid);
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

    public MemberRow(OrgMember member, bool isMember, bool isSelf, bool isVaultCreator,
        Func<MemberRow, Task> add, Func<MemberRow, Task> remove)
    {
        Member = member;
        IsSelf = isSelf;
        IsVaultCreator = isVaultCreator;
        _add = add;
        _remove = remove;
        IsMember = isMember;
    }

    public OrgMember Member { get; }

    public bool IsSelf { get; }

    public bool IsVaultCreator { get; }

    public string Name => IsSelf ? $"{Member.NombreCompleto} (tú)" : Member.NombreCompleto;

    public string Detail =>
        $"{Member.Email} · {(Member.IsAdmin ? "Admin" : "Miembro")}{(IsVaultCreator ? " · creó la bóveda" : "")}{(Member.Activo ? "" : " · inactivo")}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAdd), nameof(CanRemove), nameof(Status))]
    public partial bool IsMember { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoveText))]
    public partial bool IsConfirmingRemove { get; set; }

    public bool CanAdd => !IsMember && Member.Activo;

    public bool CanRemove => IsMember && !IsSelf && !IsVaultCreator;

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
