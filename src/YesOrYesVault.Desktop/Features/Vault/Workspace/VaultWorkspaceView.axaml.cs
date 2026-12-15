using Avalonia.Controls;
using Avalonia.Interactivity;

namespace YesOrYesVault.Desktop.Features.Vault.Workspace;

public partial class VaultWorkspaceView : UserControl
{
    /// <summary>Cuánto se desplaza la barra lateral con cada clic en un chevrón.</summary>
    private const double ScrollStep = 120;

    public VaultWorkspaceView()
    {
        InitializeComponent();

        // Se dispara al desplazarse y también cuando cambia el tamaño de la ventana o del contenido
        SidebarScroll.ScrollChanged += (_, _) => UpdateScrollHints();
    }

    private double MaxOffset => Math.Max(0, SidebarScroll.Extent.Height - SidebarScroll.Viewport.Height);

    /// <summary>El chevrón de arriba aparece si hay contenido oculto arriba; el de abajo, si hay abajo.</summary>
    private void UpdateScrollHints()
    {
        double y = SidebarScroll.Offset.Y;
        ScrollUpHint.IsVisible = y > 1;
        ScrollDownHint.IsVisible = y < MaxOffset - 1;
    }

    private void OnScrollUpClick(object? sender, RoutedEventArgs e) =>
        SidebarScroll.Offset = SidebarScroll.Offset.WithY(Math.Max(0, SidebarScroll.Offset.Y - ScrollStep));

    private void OnScrollDownClick(object? sender, RoutedEventArgs e) =>
        SidebarScroll.Offset = SidebarScroll.Offset.WithY(Math.Min(MaxOffset, SidebarScroll.Offset.Y + ScrollStep));
}
