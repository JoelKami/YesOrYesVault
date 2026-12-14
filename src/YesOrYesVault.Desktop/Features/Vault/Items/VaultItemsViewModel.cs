using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Core.Vault;
using YesOrYesVault.Desktop.Features.Vault.Items.Editor;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Items;

/// <summary>
/// Contenido de una bóveda (personal o compartida): chips de categorías, búsqueda,
/// lista de credenciales y editor. Todo se descifra una vez al abrir; filtrar y buscar
/// es local, sin ir a Firestore.
/// </summary>
public partial class VaultItemsViewModel : ViewModelBase, IDisposable
{
    private readonly OpenedVault _vault;
    private readonly ClipboardService _clipboard;
    private readonly Action? _onManageMembers;

    private List<VaultCategory> _categories = [];
    private List<VaultCredential> _credentials = [];
    private bool _suppressSelection;

    /// <param name="onManageMembers">Solo para bóvedas compartidas abiertas por un admin; null oculta el botón.</param>
    public VaultItemsViewModel(OpenedVault vault, ClipboardService clipboard, Action? onManageMembers = null)
    {
        _vault = vault;
        _clipboard = clipboard;
        _onManageMembers = onManageMembers;
        SearchText = "";
        NewCategoryName = "";
    }

    public string VaultName => _vault.Name;

    public string VaultKind => _vault.IsShared ? "Bóveda compartida" : "Bóveda personal";

    public bool CanManageMembers => _onManageMembers is not null;

    [RelayCommand]
    private void ManageMembers() => _onManageMembers?.Invoke();

    public ObservableCollection<CategoryFilter> Filters { get; } = [];

    public ObservableCollection<CredentialListItem> VisibleCredentials { get; } = [];

    public bool IsListEmpty => VisibleCredentials.Count == 0;

    public string EmptyMessage =>
        _credentials.Count == 0
            ? "La bóveda está vacía. La primera credencial se agrega con “+ Nueva”."
            : "No hay credenciales que coincidan.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCategoryCommand))]
    public partial CategoryFilter? SelectedFilter { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; }

    [ObservableProperty]
    public partial CredentialListItem? SelectedCredential { get; set; }

    [ObservableProperty]
    public partial CredentialEditorViewModel? Editor { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCategoryCommand))]
    public partial string NewCategoryName { get; set; }

    partial void OnSelectedFilterChanged(CategoryFilter? value) => ApplyFilter();

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSelectedCredentialChanged(CredentialListItem? value)
    {
        if (!_suppressSelection && value is not null) OpenEditor(value.Credential);
    }

    // ─── Carga ───────────────────────────────────────────────────────────────

    public Task LoadAsync() => RunAsync(async () =>
    {
        _categories = (await _vault.GetCategoriesAsync()).ToList();
        _credentials = (await _vault.GetCredentialsAsync()).ToList();
        RebuildFilters();

        if (_vault.LastUnreadableCount > 0)
            ErrorMessage = $"{_vault.LastUnreadableCount} credencial(es) no se pudieron descifrar (dañadas o alteradas).";
    }, busyMessage: "Descifrando la bóveda…");

    // ─── Credenciales ────────────────────────────────────────────────────────

    [RelayCommand]
    private void NewCredential()
    {
        Select(null);
        OpenEditor(null);
    }

    private void OpenEditor(VaultCredential? existing)
    {
        string? defaultCategory = SelectedFilter?.Kind == CategoryFilterKind.Category ? SelectedFilter.CategoryId : null;

        Editor = new CredentialEditorViewModel(
            _vault, _clipboard, _categories, existing, defaultCategory,
            onSaved: OnCredentialSaved,
            onDeleted: OnCredentialDeleted,
            onClosed: CloseEditor);
    }

    private void OnCredentialSaved(VaultCredential saved)
    {
        int index = _credentials.FindIndex(c => c.Id == saved.Id);
        if (index >= 0) _credentials[index] = saved;
        else _credentials.Add(saved);

        RebuildFilters(); // actualiza contadores (y ya llama a ApplyFilter)
        Select(VisibleCredentials.FirstOrDefault(i => i.Credential.Id == saved.Id));
    }

    private void OnCredentialDeleted(string id)
    {
        _credentials.RemoveAll(c => c.Id == id);
        RebuildFilters();
        CloseEditor();
    }

    private void CloseEditor()
    {
        Editor = null;
        Select(null);
    }

    // ─── Categorías ──────────────────────────────────────────────────────────

    private bool CanAddCategory() =>
        !string.IsNullOrWhiteSpace(NewCategoryName)
        && !_categories.Any(c => string.Equals(c.Name, NewCategoryName.Trim(), StringComparison.CurrentCultureIgnoreCase));

    [RelayCommand(CanExecute = nameof(CanAddCategory))]
    private Task AddCategoryAsync() => RunAsync(async () =>
    {
        var category = await _vault.CreateCategoryAsync(NewCategoryName);
        _categories.Add(category);
        NewCategoryName = "";
        RebuildFilters();
        SelectedFilter = Filters.FirstOrDefault(f => f.CategoryId == category.Id);
    });

    private bool CanDeleteCategory() => SelectedFilter?.Kind == CategoryFilterKind.Category;

    [RelayCommand(CanExecute = nameof(CanDeleteCategory))]
    private Task DeleteCategoryAsync() => RunAsync(async () =>
    {
        string categoryId = SelectedFilter!.CategoryId!;
        string name = SelectedFilter.Label;
        var affected = _credentials.Where(c => c.CategoryId == categoryId).Select(c => c.Id).ToList();

        await _vault.DeleteCategoryAsync(categoryId, affected);

        _categories.RemoveAll(c => c.Id == categoryId);
        _credentials = _credentials
            .Select(c => c.CategoryId == categoryId ? c with { CategoryId = null } : c)
            .ToList();

        Editor = null;
        RebuildFilters();
        InfoMessage = affected.Count > 0
            ? $"Categoría “{name}” eliminada. Sus {affected.Count} credencial(es) pasaron a “Sin categoría”."
            : $"Categoría “{name}” eliminada.";
    });

    // ─── Filtrado ────────────────────────────────────────────────────────────

    private void RebuildFilters()
    {
        string? selectedKey = SelectedFilter?.Key;

        var categoryIds = _categories.Select(c => c.Id).ToHashSet();
        var countByCategory = _credentials
            .Where(c => c.CategoryId is not null)
            .GroupBy(c => c.CategoryId!)
            .ToDictionary(g => g.Key, g => g.Count());
        int uncategorized = _credentials.Count(c => c.CategoryId is null || !categoryIds.Contains(c.CategoryId));

        Filters.Clear();
        Filters.Add(CategoryFilter.All(_credentials.Count));
        Filters.Add(CategoryFilter.Uncategorized(uncategorized));
        foreach (var category in _categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
            Filters.Add(CategoryFilter.For(category, countByCategory.GetValueOrDefault(category.Id)));

        SelectedFilter = Filters.FirstOrDefault(f => f.Key == selectedKey) ?? Filters[0];
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var categoryNames = _categories.ToDictionary(c => c.Id, c => c.Name);
        IEnumerable<VaultCredential> query = _credentials;

        query = SelectedFilter?.Kind switch
        {
            CategoryFilterKind.Uncategorized =>
                query.Where(c => c.CategoryId is null || !categoryNames.ContainsKey(c.CategoryId)),
            CategoryFilterKind.Category =>
                query.Where(c => c.CategoryId == SelectedFilter.CategoryId),
            _ => query
        };

        string search = SearchText.Trim();
        if (search.Length > 0)
        {
            query = query.Where(c =>
                c.Data.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || c.Data.Username.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || c.Data.Url.Contains(search, StringComparison.CurrentCultureIgnoreCase));
        }

        string? selectedId = SelectedCredential?.Credential.Id;

        VisibleCredentials.Clear();
        foreach (var credential in query.OrderBy(c => c.Data.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            string? categoryName = credential.CategoryId is not null
                ? categoryNames.GetValueOrDefault(credential.CategoryId)
                : null;
            VisibleCredentials.Add(new CredentialListItem(credential, categoryName));
        }

        Select(VisibleCredentials.FirstOrDefault(i => i.Credential.Id == selectedId));
        OnPropertyChanged(nameof(IsListEmpty));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    /// <summary>Cambia la selección de la lista sin abrir el editor.</summary>
    private void Select(CredentialListItem? item)
    {
        _suppressSelection = true;
        SelectedCredential = item;
        _suppressSelection = false;
    }

    public void Dispose() => _vault.Dispose();
}
