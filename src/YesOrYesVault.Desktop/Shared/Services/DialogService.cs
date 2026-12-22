using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using YesOrYesVault.Desktop.Shell;

namespace YesOrYesVault.Desktop.Shared.Services;

/// <summary>
/// Diálogos modales sobre la ventana principal. El contenido es un ViewModel:
/// su vista se resuelve con el ViewLocator, igual que las pantallas normales.
/// Se conecta a la ventana principal al arrancar la app (ver App.axaml.cs).
/// </summary>
public sealed class DialogService
{
    private Window? _owner;
    private Window? _current;

    public void Attach(Window owner) => _owner = owner;

    /// <summary>Muestra el diálogo y termina cuando se cierra (botón, Esc o <see cref="CloseCurrent"/>).</summary>
    /// <param name="edgeToEdge">
    /// true = sin margen interno: la vista dibuja sus propios bordes (p. ej. paneles laterales o pie fijo).
    /// </param>
    /// <param name="canClose">
    /// Si devuelve false, el diálogo no se cierra (ni con Esc, ni con la X, ni con <see cref="CloseCurrent"/>).
    /// Sirve p. ej. para no perder un código de recuperación que aún no se confirma como guardado.
    /// </param>
    public async Task ShowAsync(
        ViewModelBase content, string title, double width = 540, bool edgeToEdge = false, Func<bool>? canClose = null)
    {
        if (_owner is null) return;

        var window = new Window
        {
            Title = title,
            Width = width,
            MaxHeight = MaxDialogHeight(),
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = edgeToEdge
                ? new ContentControl { Content = content }
                : new Border
                {
                    Padding = new Thickness(26, 20, 26, 22),
                    Child = new ContentControl { Content = content }
                }
        };

        window.Opened += (_, _) => WindowsTitleBar.Apply(window);
        if (canClose is not null)
        {
            window.Closing += (_, e) =>
            {
                if (!canClose()) e.Cancel = true;
            };
        }
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) window.Close();
        };

        _current = window;
        try
        {
            await window.ShowDialog(_owner);
        }
        finally
        {
            if (ReferenceEquals(_current, window)) _current = null;
        }
    }

    public void CloseCurrent() => _current?.Close();

    /// <summary>
    /// 820 como máximo, pero sin pasar del alto útil de la pantalla de la ventana principal
    /// (menos un margen): en laptops chicas el diálogo no se sale y su contenido se desplaza.
    /// </summary>
    private double MaxDialogHeight()
    {
        const double max = 820;
        if (_owner?.Screens.ScreenFromWindow(_owner) is not { } screen) return max;

        double available = screen.WorkingArea.Height / screen.Scaling - 48;
        return Math.Clamp(available, 360, max);
    }
}
