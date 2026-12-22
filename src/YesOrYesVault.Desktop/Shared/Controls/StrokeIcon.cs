using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path; // evita el choque con System.IO.Path

namespace YesOrYesVault.Desktop.Shared.Controls;

/// <summary>
/// Ícono de trazo (estilo "outline") dibujado en una cuadrícula de 24×24 y escalado al tamaño
/// del control. Toma el color de <c>Foreground</c> del contenedor (p. ej. el botón), así que
/// cambia solo con los estados :pointerover del botón. Las figuras están en <see cref="Icons"/>.
/// </summary>
public sealed class StrokeIcon : Decorator
{
    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<StrokeIcon, Geometry?>(nameof(Data));

    private readonly Path _path = new()
    {
        StrokeThickness = 2,
        StrokeLineCap = PenLineCap.Round,
        StrokeJoin = PenLineJoin.Round
    };

    public StrokeIcon()
    {
        Width = 16;
        Height = 16;

        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(_path);
        Child = new Viewbox { Child = canvas };

        _path.Bind(Path.DataProperty, this.GetObservable(DataProperty));
        _path.Bind(Shape.StrokeProperty, this.GetObservable(TextElement.ForegroundProperty));
    }

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }
}

/// <summary>Figuras de los íconos (cuadrícula de 24×24, solo trazos).</summary>
public static class Icons
{
    public static readonly Geometry Copy =
        Geometry.Parse("M11,9 H19 A2,2 0 0 1 21,11 V19 A2,2 0 0 1 19,21 H11 A2,2 0 0 1 9,19 V11 A2,2 0 0 1 11,9 Z M5,15 V5 A2,2 0 0 1 7,3 H15");

    public static readonly Geometry Eye =
        Geometry.Parse("M2,12 C2,12 5.5,5 12,5 C18.5,5 22,12 22,12 C22,12 18.5,19 12,19 C5.5,19 2,12 2,12 Z M12,9 A3,3 0 1 1 12,15 A3,3 0 1 1 12,9 Z");

    public static readonly Geometry EyeOff =
        Geometry.Parse("M3,3 L21,21 M10.6,5.1 C11.1,5 11.5,5 12,5 C18.5,5 22,12 22,12 C21.4,13.2 20.6,14.3 19.7,15.2 M6.6,6.6 C3.7,8.4 2,12 2,12 C2,12 5.5,19 12,19 C13.8,19 15.4,18.5 16.7,17.7 M9.9,9.9 A3,3 0 0 0 14.1,14.1");

    public static readonly Geometry Sparkle =
        Geometry.Parse("M12,3 L13.8,7.7 L18.5,9.5 L13.8,11.3 L12,16 L10.2,11.3 L5.5,9.5 L10.2,7.7 Z M19,15 L19.8,17.2 L22,18 L19.8,18.8 L19,21 L18.2,18.8 L16,18 L18.2,17.2 Z");

    public static readonly Geometry Globe =
        Geometry.Parse("M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 Z M3,12 H21 M12,3 C16,8 16,16 12,21 M12,3 C8,8 8,16 12,21");

    public static readonly Geometry Lock =
        Geometry.Parse("M6,11 H18 A2,2 0 0 1 20,13 V19 A2,2 0 0 1 18,21 H6 A2,2 0 0 1 4,19 V13 A2,2 0 0 1 6,11 Z M8,11 V7 A4,4 0 0 1 16,7 V11");

    public static readonly Geometry Check = Geometry.Parse("M5,12 L10,17 L19,7");

    public static readonly Geometry Close = Geometry.Parse("M6,6 L18,18 M18,6 L6,18");

    /// <summary>Dos dados encimados: generar al azar.</summary>
    public static readonly Geometry Dice = Geometry.Parse(
        // Dado de atrás (solo la parte que no tapa el de enfrente)
        "M7.11,14.47 L6.86,14.51 L6.62,14.55 L6.37,14.59 L6.12,14.55 L5.88,14.51 L5.63,14.47 L5.41,14.36 " +
        "L5.18,14.25 L4.96,14.13 L4.78,13.96 L4.61,13.78 L4.43,13.6 L4.31,13.38 L4.2,13.16 L4.09,12.93 " +
        "L3.5,11.13 L2.91,9.32 L2.33,7.51 L2.29,7.26 L2.25,7.02 L2.21,6.77 L2.25,6.52 L2.29,6.28 " +
        "L2.33,6.03 L2.44,5.81 L2.55,5.58 L2.67,5.36 L2.84,5.18 L3.02,5.01 L3.2,4.83 L3.42,4.71 L3.64,4.6 " +
        "L3.87,4.49 L5.67,3.9 L7.48,3.31 L9.29,2.73 L9.54,2.69 L9.78,2.65 L10.03,2.61 L10.28,2.65 " +
        "L10.52,2.69 L10.77,2.73 L10.99,2.84 L11.22,2.95 L11.44,3.07 L11.62,3.24 L11.79,3.42 L11.97,3.6 " +
        "L12.09,3.82 L12.2,4.04 L12.31,4.27 L12.9,6.07 " +
        // Dado de enfrente
        "M19.3,9.68 L20.07,9.95 L20.72,10.44 L21.19,11.11 L21.42,11.88 L21.41,12.7 L20.32,18.9 " +
        "L20.05,19.67 L19.56,20.32 L18.89,20.79 L18.12,21.02 L17.3,21.01 L11.1,19.92 L10.33,19.65 " +
        "L9.68,19.16 L9.21,18.49 L8.98,17.72 L8.99,16.9 L10.08,10.7 L10.35,9.93 L10.84,9.28 L11.51,8.81 " +
        "L12.28,8.58 L13.1,8.59 Z " +
        // Puntos
        "M4.63,6.78 h0.01 M8.2,8.6 h0.01 M10.02,5.03 h0.01 M6.38,12.17 h0.01 M12.68,11.2 h0.01 " +
        "M18.8,12.28 h0.01 M15.2,14.8 h0.01 M11.6,17.32 h0.01 M17.72,18.4 h0.01");

    public static readonly Geometry Fingerprint = Geometry.Parse(
        "M12,11 C12,14 11,17 9,19 M8,6.5 A6,6 0 0 1 18,11 C18,13 17.7,15 17,17 " +
        "M6,9 A6,6 0 0 0 5.5,11.5 C5.5,13 5.2,14.5 4.5,16 M12,7 A4,4 0 0 1 16,11 C16,14 15.4,16.6 14.2,19 " +
        "M8.5,11 A3.5,3.5 0 0 1 15.5,11");

    public static readonly Geometry Key =
        Geometry.Parse("M8,11 A4,4 0 1 1 8,19 A4,4 0 1 1 8,11 Z M10.8,12.2 L20,3 M17,6 L20,9 M14,9 L16,11");

    public static readonly Geometry ArrowRight = Geometry.Parse("M5,12 H19 M13,6 L19,12 L13,18");

    public static readonly Geometry CheckCircle =
        Geometry.Parse("M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 Z M8,12 L11,15 L16,9");

    public static readonly Geometry AlertCircle =
        Geometry.Parse("M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 Z M12,8 V13 M12,16 H12.01");

    public static readonly Geometry Plus = Geometry.Parse("M12,5 V19 M5,12 H19");

    /// <summary>Persona con un "+" a la izquierda: unirse a algo.</summary>
    public static readonly Geometry UserPlus = Geometry.Parse(
        "M15,4 A4,4 0 1 1 15,12 A4,4 0 1 1 15,4 Z M8,21 A7,7 0 0 1 22,21 M5,8 V14 M2,11 H8");

    /// <summary>Dos personas: un equipo.</summary>
    public static readonly Geometry Users = Geometry.Parse(
        "M9,3 A4,4 0 1 1 9,11 A4,4 0 1 1 9,3 Z M2,21 V19 A4,4 0 0 1 6,15 H12 A4,4 0 0 1 16,19 V21 " +
        "M16,3.2 A4,4 0 0 1 16,10.8 M22,21 V19 A4,4 0 0 0 19,15.2");

    /// <summary>Edificio: organización.</summary>
    public static readonly Geometry Building = Geometry.Parse(
        "M4,21 V5 A2,2 0 0 1 6,3 H14 A2,2 0 0 1 16,5 V21 M16,9 H18 A2,2 0 0 1 20,11 V21 " +
        "M2,21 H22 M8,7 H12 M8,11 H12 M8,15 H12");

    public static readonly Geometry User =
        Geometry.Parse("M12,4 A4,4 0 1 1 12,12 A4,4 0 1 1 12,4 Z M5,21 A7,7 0 0 1 19,21");

    public static readonly Geometry Mail =
        Geometry.Parse("M5,5 H19 A2,2 0 0 1 21,7 V17 A2,2 0 0 1 19,19 H5 A2,2 0 0 1 3,17 V7 A2,2 0 0 1 5,5 Z M3,7 L12,13 L21,7");

    /// <summary>Monitor y teléfono: dispositivos.</summary>
    public static readonly Geometry Devices = Geometry.Parse(
        "M3,5 H15 A1,1 0 0 1 16,6 V14 A1,1 0 0 1 15,15 H3 A1,1 0 0 1 2,14 V6 A1,1 0 0 1 3,5 Z " +
        "M6,19 H12 M9,15 V19 M18,9 H21 A1,1 0 0 1 22,10 V19 A1,1 0 0 1 21,20 H18 A1,1 0 0 1 17,19 V10 A1,1 0 0 1 18,9 Z");

    /// <summary>Flecha hacia abajo sobre una bandeja: exportar / descargar.</summary>
    public static readonly Geometry Download = Geometry.Parse(
        "M12,3 V15 M7,10 L12,15 L17,10 M4,17 V19 A2,2 0 0 0 6,21 H18 A2,2 0 0 0 20,19 V17");

    /// <summary>Carpeta abierta: abrir un archivo.</summary>
    public static readonly Geometry FolderOpen = Geometry.Parse(
        "M3,19 V6 A2,2 0 0 1 5,4 H9 L11,6 H17 A2,2 0 0 1 19,8 V10 " +
        "M3,19 L6,11 A1.5,1.5 0 0 1 7.4,10 H20.5 A1,1 0 0 1 21.4,11.3 L19,19 Z");
}
