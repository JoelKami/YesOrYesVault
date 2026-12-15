using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Desktop.Shared;

namespace YesOrYesVault.Desktop.Features.Organizations.Welcome;

/// <summary>Se muestra cuando el usuario aún no pertenece a ninguna organización.</summary>
public partial class OrganizationWelcomeViewModel : ViewModelBase
{
    private readonly Action _onCreate;
    private readonly Action _onJoin;
    private readonly Action _onSkip;

    public OrganizationWelcomeViewModel(Action onCreate, Action onJoin, Action onSkip)
    {
        _onCreate = onCreate;
        _onJoin = onJoin;
        _onSkip = onSkip;
    }

    [RelayCommand]
    private void Create() => _onCreate();

    [RelayCommand]
    private void Join() => _onJoin();

    [RelayCommand]
    private void Skip() => _onSkip();
}
