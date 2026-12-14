using Avalonia.Controls;
using Avalonia.Controls.Templates;
using YesOrYesVault.Desktop.Shared;

namespace YesOrYesVault.Desktop.Navigation;

/// <summary>
/// Resuelve la vista de cada ViewModel por convención: misma carpeta y mismo namespace,
/// con el sufijo "ViewModel" cambiado por "View".
/// <c>Features.Auth.Login.LoginViewModel</c> → <c>Features.Auth.Login.LoginView</c>.
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    private const string ViewModelSuffix = "ViewModel";

    public Control? Build(object? param)
    {
        if (param is null) return null;

        var viewModelType = param.GetType();
        string viewModelName = viewModelType.FullName!;
        string viewName = viewModelName.EndsWith(ViewModelSuffix, StringComparison.Ordinal)
            ? viewModelName[..^ViewModelSuffix.Length] + "View"
            : viewModelName;

        var viewType = viewModelType.Assembly.GetType(viewName);
        return viewType is not null
            ? (Control)Activator.CreateInstance(viewType)!
            : new TextBlock { Text = $"No se encontró la vista {viewName}" };
    }

    public bool Match(object? data) => data is ViewModelBase;
}
