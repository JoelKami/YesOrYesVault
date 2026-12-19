using Avalonia.Controls;
using YesOrYesVault.Desktop.Shared.Controls;

namespace YesOrYesVault.Desktop.Features.Vault.Members;

public partial class VaultMembersView : UserControl
{
    public VaultMembersView()
    {
        InitializeComponent();
        TwoColumnLayout.Attach(this, LeftColumn, RightColumn);
    }
}
