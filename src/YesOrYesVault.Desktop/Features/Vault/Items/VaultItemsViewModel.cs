using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Core.Vault;
using YesOrYesVault.Desktop.Features.Vault.Items.Categories;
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
        OpenedVault vault, ClipboardService clipboard, DialogService dialogs, Action? onManageMembers = null, string? organizationName = null)
    {
        _vault = vault;
        _clipboard = clipboard;
        _dialogs = dialogs;
        _onManageMembers = onManageMembers;
        OrganizationName = organizationName;
        SearchText = "";
        CategorySearch = "";
    }

    public string VaultName => _vault.Name;

    public string VaultKind => _vault.IsShared ? "Bóveda compartida" : "Bóveda personal";

    /// <summary>Se muestra encima del nombre de la bóveda, solo en las compartidas.</summary>
    public string? OrganizationName { get; }
    public bool HasOrganization => !string.IsNullOrEmpty(OrganizationName);

    public bool CanManageMembers => _onManageMembers is not null;

    public ObservableCollection<CategoryFilter> Filters { get; } = [];

    public ObservableCollection<CredentialRow> VisibleCredentials { get; } = [];

    public bool IsListEmpty => VisibleCredentials.Count == 0;

    public string EmptyMessage =>
        _credentials.Count == 0
            ? "La bóveda está vacía. La primera credencial se agrega con “+ Nueva”."
            : "No hay credenciales que coincidan.";

    [ObservableProperty]
    public partial CategoryFilter? SelectedFilter { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; }

    partial void OnSelectedFilterChanged(CategoryFilter? value)
    {
        foreach (var chip in Chips) chip.IsSelected = chip.Filter.Key == value?.Key;
        ApplyFilter();
    }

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
                RebuildFilters(); // el chip nuevo aparece también en la barra
            },
            onUpdated: OnCredentialSaved); // actualiza la fila sin cerrar el diálogo (p. ej. al borrar el historial)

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

    // ─── Barra de categorías: chips ──────────────────────────────────────────

    /// <summary>
    /// Chips de la barra, en orden estable: "Todas", luego las categorías con más credenciales
    /// (empates por nombre) y al final "Sin categoría" (solo si tiene credenciales o está elegida).
    /// Un orden estable evita que los chips cambien de lugar mientras se recorren con las flechas.
    /// </summary>
    public ObservableCollection<CategoryChip> Chips { get; } = [];

    private IEnumerable<CategoryFilter> OrderedFilters() =>
        Filters.Where(f => f.Kind == CategoryFilterKind.All)
            .Concat(Filters.Where(f => f.Kind == CategoryFilterKind.Category)
                .OrderByDescending(f => f.Count)
                .ThenBy(f => f.Label, StringComparer.CurrentCultureIgnoreCase))
            .Concat(Filters.Where(f => f.Kind == CategoryFilterKind.Uncategorized
                                       && (f.Count > 0 || f.Key == SelectedFilter?.Key)));

    private void RebuildChips()
    {
        Chips.Clear();
        foreach (var filter in OrderedFilters())
            Chips.Add(new CategoryChip(filter, filter.Key == SelectedFilter?.Key, Select));
    }

    private void Select(CategoryFilter filter) => SelectedFilter = Filters.FirstOrDefault(f => f.Key == filter.Key);

    // ─── Barra de categorías: selector con búsqueda ──────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCreateFromSearch), nameof(CreateFromSearchText))]
    public partial string CategorySearch { get; set; }

    public ObservableCollection<CategoryFilter> PickerResults { get; } = [];

    [ObservableProperty]
    public partial CategoryFilter? PickerHighlight { get; set; }

    partial void OnCategorySearchChanged(string value) => UpdatePickerResults();

    /// <summary>Se puede crear si se escribió algo y no hay una categoría con ese nombre exacto.</summary>
    public bool CanCreateFromSearch =>
        !string.IsNullOrWhiteSpace(CategorySearch)
        && !_categories.Any(c => string.Equals(c.Name, CategorySearch.Trim(), StringComparison.CurrentCultureIgnoreCase));

    public string CreateFromSearchText => $"+ Crear “{CategorySearch.Trim()}”";

    /// <summary>Al abrir el selector: búsqueda vacía y la categoría actual resaltada.</summary>
    public void ResetPicker()
    {
        CategorySearch = "";
        UpdatePickerResults();
        PickerHighlight = PickerResults.FirstOrDefault(f => f.Key == SelectedFilter?.Key) ?? PickerResults.FirstOrDefault();
    }

    private void UpdatePickerResults()
    {
        string search = CategorySearch.Trim();
        var compare = CultureInfo.CurrentCulture.CompareInfo;

        PickerResults.Clear();
        foreach (var filter in OrderedFilters())
        {
            // Sin distinguir mayúsculas ni acentos: "categoria" encuentra "Sin categoría"
            if (search.Length == 0
                || compare.IndexOf(filter.Label, search, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
                PickerResults.Add(filter);
        }

        PickerHighlight = PickerResults.FirstOrDefault();
    }

    /// <summary>Flechas ↑ ↓ dentro del selector.</summary>
    public void MovePickerHighlight(int delta)
    {
        if (PickerResults.Count == 0) return;
        int index = PickerHighlight is null ? -1 : PickerResults.IndexOf(PickerHighlight);
        index = Math.Clamp(index + delta, 0, PickerResults.Count - 1);
        PickerHighlight = PickerResults[index];
    }

    /// <summary>
    /// Enter o clic: elige la resaltada; si no hay resultados y se puede, crea la categoría.
    /// Devuelve true si el selector debe cerrarse.
    /// </summary>
    public bool PickHighlighted()
    {
        if (PickerHighlight is not null)
        {
            Select(PickerHighlight);
            return true;
        }

        if (CanCreateFromSearch)
        {
            CreateFromSearchCommand.Execute(null);
            return true;
        }

        return false;
    }

    [RelayCommand]
    private Task CreateFromSearchAsync() => RunAsync(async () =>
    {
        if (!CanCreateFromSearch) return;
        var category = await _vault.CreateCategoryAsync(CategorySearch.Trim());
        _categories.Add(category);
        RebuildFilters();
        SelectedFilter = Filters.FirstOrDefault(f => f.CategoryId == category.Id);
        InfoMessage = $"Categoría “{category.Name}” creada.";
    }, busyMessage: "Creando la categoría…");

    // ─── Administrar categorías (diálogo) ────────────────────────────────────

    [RelayCommand]
    private Task ManageCategoriesAsync()
    {
        var manager = new ManageCategoriesViewModel(
            _vault,
            _categories,
            countFor: id => _credentials.Count(c => c.CategoryId == id),
            credentialIdsFor: id => _credentials.Where(c => c.CategoryId == id).Select(c => c.Id).ToList(),
            onCreated: category =>
            {
                _categories.Add(category);
                RebuildFilters();
            },
            onRenamed: category =>
            {
                int index = _categories.FindIndex(c => c.Id == category.Id);
                if (index >= 0) _categories[index] = category;
                RebuildFilters();
            },
            onDeleted: categoryId =>
            {
                _categories.RemoveAll(c => c.Id == categoryId);
                _credentials = _credentials
                    .Select(c => c.CategoryId == categoryId ? c with { CategoryId = null } : c)
                    .ToList();
                RebuildFilters();
            },
            onClosed: _dialogs.CloseCurrent);

        return _dialogs.ShowAsync(manager, "Categorías", width: 480);
    }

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
        RebuildChips();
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

/// <summary>Chip de la barra de categorías (se marca en rosa cuando es la categoría elegida).</summary>
public partial class CategoryChip : ObservableObject
{
    private readonly Action<CategoryFilter> _select;

    public CategoryChip(CategoryFilter filter, bool isSelected, Action<CategoryFilter> select)
    {
        Filter = filter;
        IsSelected = isSelected;
        _select = select;
    }

    public CategoryFilter Filter { get; }

    public string Label => Filter.Label;

    public int Count => Filter.Count;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [RelayCommand]
    private void Select() => _select(Filter);
}
