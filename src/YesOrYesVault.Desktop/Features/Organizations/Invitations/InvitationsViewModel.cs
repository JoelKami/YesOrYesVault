using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Organizations;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Organizations.Invitations;

public sealed record ValidityOption(string Label, TimeSpan Value);

/// <summary>Bóveda que se puede incluir en una invitación (solo las que el admin puede abrir).</summary>
public partial class VaultOption : ObservableObject
{
    public VaultOption(string id, string name, bool isSelected)
    {
        Id = id;
        Name = name;
        IsSelected = isSelected;
    }

    public string Id { get; }

    public string Name { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>
/// Invitaciones de la organización (solo admins): crear códigos (para un correo o abiertos),
/// elegir a qué bóvedas da acceso, copiarlos y revocarlos.
/// </summary>
public partial class InvitationsViewModel : ViewModelBase
{
    private static readonly TimeSpan CodeClipboardLifetime = TimeSpan.FromMinutes(5);

    private readonly OrganizationService _organizations;
    private readonly ClipboardService _clipboard;
    private readonly VaultSession _session;
    private readonly OrgSummary _org;

    public InvitationsViewModel(
        OrganizationService organizations, ClipboardService clipboard, VaultSession session,
        OrgSummary org, IReadOnlyList<SharedVaultSummary> vaults)
    {
        _organizations = organizations;
        _clipboard = clipboard;
        _session = session;
        _org = org;

        EmailDestino = "";
        foreach (var vault in vaults)
            VaultOptions.Add(new VaultOption(vault.Id, vault.Name, isSelected: vault.Name == "General"));

        SelectedValidity = ValidityOptions[1];
        SelectedUses = 1;
    }

    public string OrgName => _org.Name;

    // ─── Formulario ──────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsForSpecificEmail))]
    public partial string EmailDestino { get; set; }

    /// <summary>Con correo destino la invitación es de un solo uso.</summary>
    public bool IsForSpecificEmail => !string.IsNullOrWhiteSpace(EmailDestino);

    public IReadOnlyList<ValidityOption> ValidityOptions { get; } =
    [
        new("24 horas", TimeSpan.FromHours(24)),
        new("48 horas", TimeSpan.FromHours(48)),
        new("7 días", TimeSpan.FromDays(7)),
        new("30 días", TimeSpan.FromDays(30))
    ];

    [ObservableProperty]
    public partial ValidityOption SelectedValidity { get; set; }

    public IReadOnlyList<int> UsesOptions { get; } = [1, 5, 10, 25, 50, 100];

    [ObservableProperty]
    public partial int SelectedUses { get; set; }

    public ObservableCollection<VaultOption> VaultOptions { get; } = [];

    public bool HasNoVaultOptions => VaultOptions.Count == 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGeneratedCode))]
    public partial string? GeneratedCode { get; set; }

    public bool HasGeneratedCode => !string.IsNullOrEmpty(GeneratedCode);

    [RelayCommand]
    private Task CreateAsync() => RunAsync(async () =>
    {
        var vaultIds = VaultOptions.Where(v => v.IsSelected).Select(v => v.Id).ToList();
        var invitation = await _organizations.CreateInvitationAsync(
            _session, _org, EmailDestino, SelectedUses, SelectedValidity.Value, vaultIds);

        GeneratedCode = invitation.Code;
        EmailDestino = "";
        await LoadListAsync();
        InfoMessage = "Invitación creada. Hay que compartir el código por un canal de confianza.";
    }, busyMessage: "Creando la invitación…");

    [RelayCommand]
    private async Task CopyGeneratedCodeAsync()
    {
        if (GeneratedCode is null) return;
        await _clipboard.CopySensitiveAsync(GeneratedCode, CodeClipboardLifetime);
        InfoMessage = "Código copiado. Se borrará del portapapeles en 5 minutos.";
    }

    // ─── Lista ───────────────────────────────────────────────────────────────

    public ObservableCollection<InvitationRow> Invitations { get; } = [];

    public bool HasNoInvitations => Invitations.Count == 0;

    public Task LoadAsync() => RunAsync(LoadListAsync, busyMessage: "Cargando invitaciones…");

    private async Task LoadListAsync()
    {
        var names = VaultOptions.ToDictionary(v => v.Id, v => v.Name);
        var invitations = await _organizations.ListInvitationsAsync(_org.Id);

        Invitations.Clear();
        foreach (var invitation in invitations)
            Invitations.Add(new InvitationRow(invitation, names, CopyAsync, RevokeAsync));

        OnPropertyChanged(nameof(HasNoInvitations));
    }

    private async Task CopyAsync(InvitationRow row)
    {
        await _clipboard.CopySensitiveAsync(row.Code, CodeClipboardLifetime);
        InfoMessage = "Código copiado. Se borrará del portapapeles en 5 minutos.";
    }

    private Task RevokeAsync(InvitationRow row) => RunAsync(async () =>
    {
        await _organizations.RevokeInvitationAsync(row.Code);
        Invitations.Remove(row);
        if (GeneratedCode == row.Code) GeneratedCode = null;
        OnPropertyChanged(nameof(HasNoInvitations));
        InfoMessage = "Invitación revocada: el código ya no funciona.";
    });
}

/// <summary>Fila de la lista de invitaciones.</summary>
public sealed class InvitationRow
{
    public InvitationRow(
        OrgInvitation invitation, IReadOnlyDictionary<string, string> vaultNames,
        Func<InvitationRow, Task> copy, Func<InvitationRow, Task> revoke)
    {
        Invitation = invitation;

        var names = invitation.VaultIds.Select(id => vaultNames.GetValueOrDefault(id, "bóveda sin acceso")).ToList();
        VaultsText = names.Count == 0 ? "Sin bóvedas" : string.Join(", ", names);

        CopyCommand = new AsyncRelayCommand(() => copy(this));
        RevokeCommand = new AsyncRelayCommand(() => revoke(this));
    }

    public OrgInvitation Invitation { get; }

    public string Code => Invitation.Code;

    public string Target => Invitation.EmailDestino is null ? "Abierta" : $"Para {Invitation.EmailDestino}";

    public string UsesText => $"{Invitation.Usos}/{Invitation.UsosMax} usos";

    public string ExpiresText => $"Caduca {Invitation.Expira.ToLocalTime():dd/MM/yyyy HH:mm}";

    public string VaultsText { get; }

    public string Status =>
        Invitation.IsExpired ? "Caducada"
        : Invitation.IsExhausted ? "Agotada"
        : "Activa";

    public bool IsUsable => Invitation.IsUsable;

    public IAsyncRelayCommand CopyCommand { get; }

    public IAsyncRelayCommand RevokeCommand { get; }
}
