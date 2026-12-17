using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace YesOrYesVault.Desktop.Features.Vault.Items.Editor;

/// <summary>Teclado y cierre del selector de categoría del editor (la lógica vive en el ViewModel).</summary>
public partial class CategoryPickerField : UserControl
{
    public CategoryPickerField()
    {
        InitializeComponent();
    }

    private CredentialEditorViewModel? Vm => DataContext as CredentialEditorViewModel;

    /// <summary>Cada vez que se abre: búsqueda vacía, categoría actual resaltada y foco en el campo.</summary>
    private void OnSearchAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        Vm?.ResetCategoryPicker();
        if (sender is TextBox box) Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Input);
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is null) return;

        switch (e.Key)
        {
            case Key.Down:
                Vm.MoveCategoryHighlight(1);
                e.Handled = true;
                break;
            case Key.Up:
                Vm.MoveCategoryHighlight(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                if (Vm.PickCategoryHighlighted()) Close();
                e.Handled = true; // que Enter no active "Guardar" del diálogo
                break;
        }
    }

    private void OnResultTapped(object? sender, TappedEventArgs e)
    {
        if (Vm?.PickCategoryHighlighted() == true) Close();
    }

    private void OnCreateClick(object? sender, RoutedEventArgs e)
    {
        Vm?.CreateCategoryFromSearchCommand.Execute(null);
        Close();
    }

    private void Close()
    {
        FieldButton.Flyout?.Hide();
        FieldButton.Focus();
    }
}
