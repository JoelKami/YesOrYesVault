using CommunityToolkit.Mvvm.ComponentModel;
using YesOrYesVault.Desktop.Shared;

namespace YesOrYesVault.Desktop.Shell;

/// <summary>Contenedor de la ventana principal: solo sabe cuál es la pantalla actual.</summary>
public partial class ShellViewModel : ObservableObject
{
    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }
}
