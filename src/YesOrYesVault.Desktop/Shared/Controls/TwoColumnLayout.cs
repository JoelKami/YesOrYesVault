using Avalonia;
using Avalonia.Controls;

namespace YesOrYesVault.Desktop.Shared.Controls;

/// <summary>
/// Dos columnas en ventanas anchas y una sola (la derecha pasa abajo) en angostas.
/// El Grid debe tener <c>ColumnDefinitions="*,20,*"</c> y <c>RowDefinitions="Auto,Auto"</c>, con la
/// columna izquierda en (0,0) y la derecha en (0,2). Se usa desde el code-behind:
/// <code>TwoColumnLayout.Attach(this, LeftColumn, RightColumn);</code>
/// </summary>
public static class TwoColumnLayout
{
    /// <summary>Por debajo de este ancho (de la vista), la columna derecha pasa abajo.</summary>
    public const double DefaultMinWidth = 860;

    public static void Attach(Control view, Control left, Control right, double minWidth = DefaultMinWidth)
    {
        bool? isWide = null;

        view.SizeChanged += (_, e) =>
        {
            bool wide = e.NewSize.Width >= minWidth;
            if (isWide == wide) return;
            isWide = wide;

            Grid.SetColumnSpan(left, wide ? 1 : 3);
            Grid.SetColumn(right, wide ? 2 : 0);
            Grid.SetColumnSpan(right, wide ? 1 : 3);
            Grid.SetRow(right, wide ? 0 : 1);
            right.Margin = wide ? default : new Thickness(0, 16, 0, 0);
        };
    }
}
