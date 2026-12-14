using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Core.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Items;

public enum CategoryFilterKind
{
    All,
    Uncategorized,
    Category
}

/// <summary>Chip de filtro: "Todas", "Sin categoría" o una categoría concreta, con su número de credenciales.</summary>
public sealed record CategoryFilter(string Key, string Label, CategoryFilterKind Kind, string? CategoryId, int Count)
{
    public string DisplayText => $"{Label} ({Count})";

    public static CategoryFilter All(int count) =>
        new("__all", "Todas", CategoryFilterKind.All, null, count);

    public static CategoryFilter Uncategorized(int count) =>
        new("__none", "Sin categoría", CategoryFilterKind.Uncategorized, null, count);

    public static CategoryFilter For(VaultCategory category, int count) =>
        new(category.Id, category.Name, CategoryFilterKind.Category, category.Id, count);
}

public enum CredentialSortColumn
{
    Name,
    Username,
    Updated
}

/// <summary>
/// Fila de la tabla de credenciales. La contraseña nunca se muestra: solo se puede copiar.
/// Cada fila trae sus propios comandos.
/// </summary>
public sealed class CredentialRow
{
    public CredentialRow(
        VaultCredential credential,
        string? categoryName,
        Func<CredentialRow, Task> open,
        Func<CredentialRow, Task> copyUsername,
        Func<CredentialRow, Task> copyPassword)
    {
        Credential = credential;
        CategoryName = categoryName;
        OpenCommand = new AsyncRelayCommand(() => open(this));
        CopyUsernameCommand = new AsyncRelayCommand(() => copyUsername(this));
        CopyPasswordCommand = new AsyncRelayCommand(() => copyPassword(this));
    }

    public VaultCredential Credential { get; }

    public string? CategoryName { get; }

    public string Title => Credential.Data.Title;

    public string Initial => string.IsNullOrWhiteSpace(Title) ? "?" : Title.Trim()[..1].ToUpperInvariant();

    /// <summary>Debajo del nombre: la categoría o, si no tiene, la URL.</summary>
    public string Secondary =>
        CategoryName ?? (string.IsNullOrWhiteSpace(Credential.Data.Url) ? "Sin categoría" : Credential.Data.Url);

    public string Username => string.IsNullOrWhiteSpace(Credential.Data.Username) ? "—" : Credential.Data.Username;

    public bool HasUsername => !string.IsNullOrWhiteSpace(Credential.Data.Username);

    public bool HasPassword => !string.IsNullOrEmpty(Credential.Data.Password);

    public string MaskedPassword => HasPassword ? "••••••••" : "—";

    public string LastChanged =>
        Credential.UpdatedAt == DateTimeOffset.MinValue
            ? "—"
            : Credential.UpdatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    public IAsyncRelayCommand OpenCommand { get; }

    public IAsyncRelayCommand CopyUsernameCommand { get; }

    public IAsyncRelayCommand CopyPasswordCommand { get; }
}
