using Avalonia.Controls;
using YesOrYesVault.Desktop.Shared.Controls;

namespace YesOrYesVault.Desktop.Features.Organizations.Settings;

public partial class OrganizationSettingsView : UserControl
{
    public OrganizationSettingsView()
    {
        InitializeComponent();
        TwoColumnLayout.Attach(this, LeftColumn, RightColumn);
    }
}
