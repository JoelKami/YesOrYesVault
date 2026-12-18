using Avalonia.Controls;

namespace YesOrYesVault.Desktop.Shell;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // La barra de título toma los colores de la app en cuanto existe el handle nativo.
        // Sin texto ni icono: el nombre ya se ve en la app y el título queda para la barra de tareas.
        Opened += (_, _) => WindowsTitleBar.Apply(this, hideCaption: true);
    }
}