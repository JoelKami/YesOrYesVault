using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace YesOrYesVault.Desktop.Features.Profile;

public partial class ProfileView : UserControl
{
    /// <summary>Por debajo de este ancho, la columna de seguridad pasa debajo de la de cuenta.</summary>
    private const double TwoColumnMinWidth = 860;

    private ProfileViewModel? _vm;
    private bool? _isWide;

    public ProfileView()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= OnViewModelPropertyChanged;
            _vm = DataContext as ProfileViewModel;
            if (_vm is not null) _vm.PropertyChanged += OnViewModelPropertyChanged;
        };

        SizeChanged += (_, e) => UpdateColumns(e.NewSize.Width);
    }

    // Dos columnas en ventanas anchas; una sola (seguridad abajo) en angostas
    private void UpdateColumns(double width)
    {
        bool wide = width >= TwoColumnMinWidth;
        if (_isWide == wide) return;
        _isWide = wide;

        Grid.SetColumnSpan(LeftColumn, wide ? 1 : 3);
        Grid.SetColumn(RightColumn, wide ? 2 : 0);
        Grid.SetColumnSpan(RightColumn, wide ? 1 : 3);
        Grid.SetRow(RightColumn, wide ? 0 : 1);
        RightColumn.Margin = wide ? default : new Thickness(0, 10, 0, 0);
    }

    // Al empezar a editar el nombre, el foco pasa al campo con todo el texto seleccionado
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ProfileViewModel.IsEditingName) || _vm?.IsEditingName != true) return;

        Dispatcher.UIThread.Post(() =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        }, DispatcherPriority.Input);
    }
}
