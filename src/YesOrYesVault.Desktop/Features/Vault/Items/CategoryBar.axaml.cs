using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace YesOrYesVault.Desktop.Features.Vault.Items;

/// <summary>
/// Comportamiento visual de la barra de categorías: flechas y difuminados según el desplazamiento,
/// la rueda del mouse mueve la fila de lado, la fila se desplaza hasta el chip elegido y el
/// selector se maneja con el teclado (↑ ↓ Enter; Esc lo cierra el propio Flyout).
/// </summary>
public partial class CategoryBar : UserControl
{
    /// <summary>Cuánto se desplaza la fila con cada flecha.</summary>
    private const double ScrollStep = 240;

    private VaultItemsViewModel? _vm;

    public CategoryBar()
    {
        InitializeComponent();
        ChipScroll.ScrollChanged += (_, _) => UpdateScrollHints();
        DataContextChanged += (_, _) => AttachViewModel(DataContext as VaultItemsViewModel);
    }

    // ─── Fila de chips ───────────────────────────────────────────────────────

    private double MaxOffset => Math.Max(0, ChipScroll.Extent.Width - ChipScroll.Viewport.Width);

    private void UpdateScrollHints()
    {
        double x = ChipScroll.Offset.X;
        bool hasLeft = x > 1;
        bool hasRight = x < MaxOffset - 1;

        LeftArrow.IsEnabled = hasLeft;
        RightArrow.IsEnabled = hasRight;
        LeftFade.IsVisible = hasLeft;
        RightFade.IsVisible = hasRight;
    }

    private void ScrollBy(double delta) =>
        ChipScroll.Offset = ChipScroll.Offset.WithX(Math.Clamp(ChipScroll.Offset.X + delta, 0, MaxOffset));

    private void OnScrollLeft(object? sender, RoutedEventArgs e) => ScrollBy(-ScrollStep);

    private void OnScrollRight(object? sender, RoutedEventArgs e) => ScrollBy(ScrollStep);

    /// <summary>La rueda (vertical) desplaza la fila de lado.</summary>
    private void OnChipWheel(object? sender, PointerWheelEventArgs e)
    {
        ScrollBy(-(e.Delta.Y + e.Delta.X) * 60);
        e.Handled = true;
    }

    /// <summary>Al elegir una categoría (desde el selector o un chip), la fila se desplaza hasta mostrarla.</summary>
    private void AttachViewModel(VaultItemsViewModel? vm)
    {
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelPropertyChanged;
        _vm = vm;
        if (_vm is not null) _vm.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VaultItemsViewModel.SelectedFilter))
            Dispatcher.UIThread.Post(ScrollToSelected, DispatcherPriority.Background);
    }

    private void ScrollToSelected()
    {
        if (_vm is null) return;
        var chip = _vm.Chips.FirstOrDefault(c => c.IsSelected);
        if (chip is null) return;

        ChipItems.ContainerFromIndex(_vm.Chips.IndexOf(chip))?.BringIntoView();
        UpdateScrollHints();
    }

    // ─── Selector con búsqueda ───────────────────────────────────────────────

    /// <summary>Cada vez que se abre: búsqueda vacía, categoría actual resaltada y foco en el campo.</summary>
    private void OnSearchAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        _vm?.ResetPicker();
        if (sender is TextBox box) Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Input);
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm is null) return;

        switch (e.Key)
        {
            case Key.Down:
                _vm.MovePickerHighlight(1);
                e.Handled = true;
                break;
            case Key.Up:
                _vm.MovePickerHighlight(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                if (_vm.PickHighlighted()) ClosePicker();
                e.Handled = true;
                break;
        }
    }

    private void OnResultTapped(object? sender, TappedEventArgs e)
    {
        if (_vm?.PickHighlighted() == true) ClosePicker();
    }

    private void OnCreateClick(object? sender, RoutedEventArgs e)
    {
        _vm?.CreateFromSearchCommand.Execute(null);
        ClosePicker();
    }

    private void ClosePicker() => PickerButton.Flyout?.Hide();
}
