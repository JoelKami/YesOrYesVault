using YesOrYesVault.Core.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Personal;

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

/// <summary>Fila de la lista de credenciales.</summary>
public sealed record CredentialListItem(VaultCredential Credential, string? CategoryName)
{
    public string Title => Credential.Data.Title;

    public string Subtitle =>
        !string.IsNullOrWhiteSpace(Credential.Data.Username) ? Credential.Data.Username
        : !string.IsNullOrWhiteSpace(Credential.Data.Url) ? Credential.Data.Url
        : CategoryName ?? "Sin categoría";

    public string Initial => string.IsNullOrWhiteSpace(Title) ? "?" : Title.Trim()[..1].ToUpperInvariant();
}
