using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Organizations;

namespace YesOrYesVault.Desktop.Features.Organizations.Join;

/// <summary>
/// Unirse a una organización con un código: primero se verifica (muestra a qué org pertenece)
/// y después se acepta. El miembro queda activo de inmediato.
/// </summary>
public partial class JoinOrganizationViewModel : ViewModelBase
{
    private readonly OrganizationService _organizations;
    private readonly VaultSession _session;
    private readonly Action<OrgSummary> _onJoined;
    private readonly Action _onCancel;

    public JoinOrganizationViewModel(
        OrganizationService organizations, VaultSession session, Action<OrgSummary> onJoined, Action onCancel)
    {
        _organizations = organizations;
        _session = session;
        _onJoined = onJoined;
        _onCancel = onCancel;
        Code = "";
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(VerifyCommand))]
    public partial string Code { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview), nameof(PreviewTitle), nameof(PreviewDetail))]
    [NotifyCanExecuteChangedFor(nameof(AcceptCommand))]
    public partial OrgInvitation? Preview { get; set; }

    public bool HasPreview => Preview is not null;

    public string PreviewTitle => Preview is null ? "" : $"Invitación a “{Preview.OrgName}”";

    public string PreviewDetail
    {
        get
        {
            if (Preview is null) return "";
            string vaults = Preview.VaultIds.Count switch
            {
                0 => "Sin acceso inicial a bóvedas compartidas (un administrador lo puede dar después).",
                1 => "Incluye acceso a 1 bóveda compartida, que se concede cuando un administrador abra la app.",
                _ => $"Incluye acceso a {Preview.VaultIds.Count} bóvedas compartidas, que se conceden cuando un administrador abra la app."
            };
            return $"Válida hasta el {Preview.Expira.ToLocalTime():dd/MM/yyyy HH:mm}. {vaults}";
        }
    }

    partial void OnCodeChanged(string value) => Preview = null; // al cambiar el código hay que verificar de nuevo

    private bool CanVerify() => Code.Replace("-", "").Replace(" ", "").Length >= 24;

    [RelayCommand(CanExecute = nameof(CanVerify))]
    private Task VerifyAsync() => RunAsync(async () =>
    {
        Preview = await _organizations.PreviewInvitationAsync(_session, Code);
    }, busyMessage: "Verificando el código…");

    private bool CanAccept() => Preview is not null;

    [RelayCommand(CanExecute = nameof(CanAccept))]
    private Task AcceptAsync() => RunAsync(async () =>
    {
        var joined = await _organizations.AcceptInvitationAsync(_session, Code);
        _onJoined(joined);
    }, busyMessage: "Uniéndose a la organización…");

    [RelayCommand]
    private void Cancel() => _onCancel();
}
