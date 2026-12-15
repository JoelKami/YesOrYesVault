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
/// Contenido de una bóveda (personal o compartida) en forma de tabla: nombre, usuario,
/// contraseña (solo copiar) y última modificación. Crear y editar se hace en un diálogo.
/// Todo se descifra una vez al abrir; filtrar, buscar y ordenar es local, sin ir a Firestore.
/// </summary>
public partial class VaultItemsViewModel : ViewModelBase, IDisposable
{
    private readonly OpenedVault _vault;
    private readonly ClipboardService _clipboard;
    private readonly DialogService _dialogs;
    private readonly Action? _onManageMembers;

    private List<VaultCategory> _categories = [];
    private List<VaultCredential> _credentials = [];

    /// <param name="onManageMembers">Solo para bóvedas compartidas abiertas por un admin; null oculta el botón.</param>
    public VaultItemsViewModel(
        OpenedVault vault, ClipboardService clipboard, DialogService dialogs, Action? onManageMembers = null)
    {
        _vault = vault;
        _clipboard = clipboard;
        _dialogs = dialogs;
        _onManageMembers = onManageMembers;
        SearchText = "";
        NewCategoryName = "";
    }

    public string VaultName => _vault.Name;

    public string VaultKind => _vault.IsShared ? "Bóveda compartida" : "Bóveda personal";

    public bool CanManageMembers => _onManageMembers is not null;

    public ObservableCollection<CategoryFilter> Filters { get; } = [];

    public ObservableCollection<CredentialRow> VisibleCredentials { get; } = [];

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
    [NotifyCanExecuteChangedFor(nameof(AddCategoryCommand))]
    public partial string NewCategoryName { get; set; }

    partial void OnSelectedFilterChanged(CategoryFilter? value) => ApplyFilter();

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    [RelayCommand]
    private void ManageMembers() => _onManageMembers?.Invoke();

    // ─── Carga ───────────────────────────────────────────────────────────────

    public Task LoadAsync() => RunAsync(async () =>
    {
        _categories = (await _vault.GetCategoriesAsync()).ToList();
        _credentials = (await _vault.GetCredentialsAsync()).ToList();
        RebuildFilters();

        if (_vault.LastUnreadableCount > 0)
            ErrorMessage = $"{_vault.LastUnreadableCount} credencial(es) no se pudieron descifrar (dañadas o alteradas).";
    }, busyMessage: "Descifrando la bóveda…");

    // ─── Ordenamiento ────────────────────────────────────────────────────────

    private CredentialSortColumn _sortColumn = CredentialSortColumn.Name;
    private bool _sortDescending;

    public string NameHeader => HeaderText("Nombre", CredentialSortColumn.Name);
    public string UsernameHeader => HeaderText("Usuario", CredentialSortColumn.Username);
    public string UpdatedHeader => HeaderText("Última modificación", CredentialSortColumn.Updated);

    private string HeaderText(string label, CredentialSortColumn column) =>
        _sortColumn == column ? $"{label} {(_sortDescending ? "▼" : "▲")}" : label;

    /// <summary>Clic en un encabezado: ordena por esa columna; otro clic invierte el orden.</summary>
    [RelayCommand]
    private void SortBy(string column)
    {
        var selected = Enum.Parse<CredentialSortColumn>(column, ignoreCase: true);

        if (_sortColumn == selected) _sortDescending = !_sortDescending;
        else
        {
            _sortColumn = selected;
            _sortDescending = selected == CredentialSortColumn.Updated; // lo más reciente primero
        }

        OnPropertyChanged(nameof(NameHeader));
        OnPropertyChanged(nameof(UsernameHeader));
        OnPropertyChanged(nameof(UpdatedHeader));
        ApplyFilter();
    }

    // ─── Credenciales (diálogo) ──────────────────────────────────────────────

    [RelayCommand]
    private Task NewCredential() => ShowEditorAsync(null);

    private Task ShowEditorAsync(VaultCredential? existing)
    {
        string? defaultCategory = SelectedFilter?.Kind == CategoryFilterKind.Category ? SelectedFilter.CategoryId : null;

        var editor = new CredentialEditorViewModel(
            _vault, _clipboard, _categories, existing, defaultCategory,
            onSaved: saved =>
            {
                OnCredentialSaved(saved);
                _dialogs.CloseCurrent();
                InfoMessage = $"“{saved.Data.Title}” guardada y cifrada ✓";
            },
            onDeleted: id =>
            {
                OnCredentialDeleted(id);
                _dialogs.CloseCurrent();
                InfoMessage = "Credencial eliminada.";
            },
            onClosed: _dialogs.CloseCurrent,
            onCategoryCreated: category =>
            {
                _categories.Add(category);
                RebuildFilters(); // el chip nuevo aparece también en la tabla
            }
        );

        return _dialogs.ShowAsync(editor, existing is null ? "Nueva credencial" : existing.Data.Title,
        width: existing is null ? 600 : 880, edgeToEdge: true);
    }

    private Task OpenRowAsync(CredentialRow row) => ShowEditorAsync(row.Credential);

    private async Task CopyUsernameAsync(CredentialRow row)
    {
        if (!row.HasUsername) return;
        await _clipboard.CopySensitiveAsync(row.Credential.Data.Username);
        InfoMessage = $"Usuario de “{row.Title}” copiado. Se borrará del portapapeles en 30 s.";
    }

    private async Task CopyPasswordAsync(CredentialRow row)
    {
        if (!row.HasPassword) return;
        await _clipboard.CopySensitiveAsync(row.Credential.Data.Password);
        InfoMessage = $"Contraseña de “{row.Title}” copiada. Se borrará del portapapeles en 30 s.";
    }

    private void OnCredentialSaved(VaultCredential saved)
    {
        int index = _credentials.FindIndex(c => c.Id == saved.Id);
        if (index >= 0) _credentials[index] = saved;
        else _credentials.Add(saved);

        RebuildFilters(); // actualiza contadores (y ya llama a ApplyFilter)
    }

    private void OnCredentialDeleted(string id)
    {
        _credentials.RemoveAll(c => c.Id == id);
        RebuildFilters();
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

        query = Sort(query);

        VisibleCredentials.Clear();
        foreach (var credential in query)
        {
            string? categoryName = credential.CategoryId is not null
                ? categoryNames.GetValueOrDefault(credential.CategoryId)
                : null;
            VisibleCredentials.Add(new CredentialRow(
                credential, categoryName, OpenRowAsync, CopyUsernameAsync, CopyPasswordAsync));
        }

        OnPropertyChanged(nameof(IsListEmpty));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    private IEnumerable<VaultCredential> Sort(IEnumerable<VaultCredential> query)
    {
        var comparer = StringComparer.CurrentCultureIgnoreCase;
        return (_sortColumn, _sortDescending) switch
        {
            (CredentialSortColumn.Username, false) => query.OrderBy(c => c.Data.Username, comparer),
            (CredentialSortColumn.Username, true) => query.OrderByDescending(c => c.Data.Username, comparer),
            (CredentialSortColumn.Updated, false) => query.OrderBy(c => c.UpdatedAt),
            (CredentialSortColumn.Updated, true) => query.OrderByDescending(c => c.UpdatedAt),
            (_, true) => query.OrderByDescending(c => c.Data.Title, comparer),
            _ => query.OrderBy(c => c.Data.Title, comparer)
        };
    }

    public void Dispose() => _vault.Dispose();
}
