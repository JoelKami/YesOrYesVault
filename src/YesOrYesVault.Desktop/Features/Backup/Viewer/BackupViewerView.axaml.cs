using Avalonia.Controls;

namespace YesOrYesVault.Desktop.Features.Backup.Viewer;

public partial class BackupViewerView : UserControl
{
    public BackupViewerView()
    {
        InitializeComponent();

        // El ScrollViewer de la lista vive dentro de la plantilla del ListBox: se conecta a los
        // chevrones cuando la plantilla ya está aplicada.
        RowList.TemplateApplied += (_, e) =>
            RowHints.Target = e.NameScope.Find<ScrollViewer>("PART_ScrollViewer");
    }
}
