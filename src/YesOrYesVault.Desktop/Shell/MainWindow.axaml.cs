using Avalonia.Controls;

namespace YesOrYesVault.Desktop.Shell;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // La barra de título toma los colores de la app en cuanto existe el handle nativo
        Opened += (_, _) => WindowsTitleBar.Apply(this);
    }
}
