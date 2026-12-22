using Avalonia.Controls;

namespace YesOrYesVault.Desktop.Features.Backup.Export;

public partial class ExportBackupView : UserControl
{
    public ExportBackupView()
    {
        InitializeComponent();

        // Abrir el desplegable o elegir una organización marca la tarjeta "Una organización"
        OrgPicker.DropDownOpened += (_, _) => SelectOrganizationScope();
        OrgPicker.SelectionChanged += (_, _) =>
        {
            if (OrgPicker.IsDropDownOpen || OrgPicker.IsKeyboardFocusWithin) SelectOrganizationScope();
        };
    }

    private void SelectOrganizationScope()
    {
        if (DataContext is ExportBackupViewModel vm) vm.IsOrganizationScope = true;
    }
}
