using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace YesOrYesVault.Desktop.Shared.Controls;

/// <summary>
/// Chevrones de desplazamiento para un <see cref="ScrollViewer"/> sin barra visible: arriba aparece
/// uno si hay contenido oculto arriba y abajo otro si hay contenido abajo, cada uno sobre un
/// degradado del color de fondo. Clic = desplazar <see cref="ScrollStep"/>.
///
/// Se coloca en la misma celda del Grid que el ScrollViewer, después de él (para quedar encima):
/// <code>
/// &lt;Grid&gt;
///     &lt;ScrollViewer x:Name="Scroll" VerticalScrollBarVisibility="Hidden"&gt;…&lt;/ScrollViewer&gt;
///     &lt;controls:ScrollHints Target="{Binding #Scroll}" FadeColor="#15121C" /&gt;
/// &lt;/Grid&gt;
/// </code>
/// Fuera de los chevrones no captura el mouse, así que el contenido de abajo sigue respondiendo.
/// </summary>
public sealed class ScrollHints : Panel
{
    public static readonly StyledProperty<ScrollViewer?> TargetProperty =
        AvaloniaProperty.Register<ScrollHints, ScrollViewer?>(nameof(Target));

    /// <summary>Color del fondo sobre el que está el contenido (el degradado se funde con él).</summary>
    public static readonly StyledProperty<Color> FadeColorProperty =
        AvaloniaProperty.Register<ScrollHints, Color>(nameof(FadeColor), Color.Parse("#15121C"));

    public static readonly StyledProperty<double> ScrollStepProperty =
        AvaloniaProperty.Register<ScrollHints, double>(nameof(ScrollStep), 140);

    public static readonly StyledProperty<double> HintHeightProperty =
        AvaloniaProperty.Register<ScrollHints, double>(nameof(HintHeight), 34);

    private static readonly IBrush IdleStroke = new SolidColorBrush(Color.Parse("#8E86A0"));
    private static readonly IBrush HoverStroke = new SolidColorBrush(Color.Parse("#D65A8B"));
    private static readonly IBrush HoverBackground = new SolidColorBrush(Color.Parse("#262033"));

    private readonly Border _up;
    private readonly Border _down;
    private ScrollViewer? _subscribed;

    public ScrollHints()
    {
        _up = CreateHint(isTop: true);
        _down = CreateHint(isTop: false);
        Children.Add(_up);
        Children.Add(_down);
        UpdateFades();
    }

    public ScrollViewer? Target
    {
        get => GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    public Color FadeColor
    {
        get => GetValue(FadeColorProperty);
        set => SetValue(FadeColorProperty, value);
    }

    public double ScrollStep
    {
        get => GetValue(ScrollStepProperty);
        set => SetValue(ScrollStepProperty, value);
    }

    public double HintHeight
    {
        get => GetValue(HintHeightProperty);
        set => SetValue(HintHeightProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == TargetProperty)
        {
            if (_subscribed is not null) _subscribed.ScrollChanged -= OnScrollChanged;
            _subscribed = Target;
            if (_subscribed is not null) _subscribed.ScrollChanged += OnScrollChanged;
            UpdateVisibility();
        }
        else if (change.Property == FadeColorProperty)
        {
            UpdateFades();
        }
        else if (change.Property == HintHeightProperty)
        {
            _up.Height = _down.Height = HintHeight;
        }
    }

    // Se dispara al desplazarse y también cuando cambia el tamaño de la ventana o del contenido
    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e) => UpdateVisibility();

    private double MaxOffset => Target is { } s ? Math.Max(0, s.Extent.Height - s.Viewport.Height) : 0;

    private void UpdateVisibility()
    {
        double y = Target?.Offset.Y ?? 0;
        _up.IsVisible = Target is not null && y > 1;
        _down.IsVisible = Target is not null && y < MaxOffset - 1;
    }

    private void ScrollBy(double delta)
    {
        if (Target is not { } s) return;
        s.Offset = s.Offset.WithY(Math.Clamp(s.Offset.Y + delta, 0, MaxOffset));
    }

    private void UpdateFades()
    {
        var solid = FadeColor;
        var clear = Color.FromArgb(0, solid.R, solid.G, solid.B);
        _up.Background = Gradient(solid, clear);
        _down.Background = Gradient(clear, solid);
    }

    private static LinearGradientBrush Gradient(Color top, Color bottom) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(top, 0), new GradientStop(bottom, 1) }
    };

    /// <summary>Franja con degradado y, al centro, el chevrón clicable.</summary>
    private Border CreateHint(bool isTop)
    {
        var path = new Path
        {
            Data = Geometry.Parse(isTop ? "M0,6 L6,0 L12,6" : "M0,0 L6,6 L12,0"),
            Width = 12,
            Height = 6,
            Stroke = IdleStroke,
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round
        };

        var arrow = new Border
        {
            Child = path,
            Background = Brushes.Transparent, // con fondo (aunque transparente) recibe el clic en toda su área
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = isTop ? VerticalAlignment.Top : VerticalAlignment.Bottom,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        ToolTip.SetTip(arrow, isTop ? "Subir" : "Bajar");

        arrow.PointerEntered += (_, _) => { arrow.Background = HoverBackground; path.Stroke = HoverStroke; };
        arrow.PointerExited += (_, _) => { arrow.Background = Brushes.Transparent; path.Stroke = IdleStroke; };
        arrow.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(arrow).Properties.IsLeftButtonPressed) return;
            ScrollBy(isTop ? -ScrollStep : ScrollStep);
            e.Handled = true;
        };

        return new Border
        {
            Height = HintHeight,
            VerticalAlignment = isTop ? VerticalAlignment.Top : VerticalAlignment.Bottom,
            IsVisible = false,
            Child = arrow
        };
    }
}
