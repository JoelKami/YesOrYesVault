using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Core.Vault;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Items.Categories;

/// <summary>
/// Diálogo para crear, renombrar y eliminar categorías de la bóveda abierta.
/// Los cambios se guardan al momento; la bóveda se entera por los callbacks.
/// </summary>
public partial class ManageCategoriesViewModel : ViewModelBase
{
    private readonly OpenedVault _vault;
    private readonly Func<string, int> _countFor;
    private readonly Func<string, List<string>> _credentialIdsFor;
    private readonly Action<VaultCategory> _onCreated;
    private readonly Action<VaultCategory> _onRenamed;
    private readonly Action<string> _onDeleted;
    private readonly Action _onClosed;

    public ManageCategoriesViewModel(
        OpenedVault vault,
        IEnumerable<VaultCategory> categories,
        Func<string, int> countFor,
        Func<string, List<string>> credentialIdsFor,
        Action<VaultCategory> onCreated,
        Action<VaultCategory> onRenamed,
        Action<string> onDeleted,
        Action onClosed)
    {
        _vault = vault;
        _countFor = countFor;
        _credentialIdsFor = credentialIdsFor;
        _onCreated = onCreated;
        _onRenamed = onRenamed;
        _onDeleted = onDeleted;
        _onClosed = onClosed;
        NewName = "";

        foreach (var category in categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
            Rows.Add(CreateRow(category));
    }

    public ObservableCollection<CategoryRow> Rows { get; } = [];

    public bool HasNoCategories => Rows.Count == 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial string NewName { get; set; }

    private bool NameIsFree(string name, string? exceptId = null) =>
        !Rows.Any(r => r.Category.Id != exceptId
                       && string.Equals(r.Category.Name, name.Trim(), StringComparison.CurrentCultureIgnoreCase));

    private bool CanAdd() => !string.IsNullOrWhiteSpace(NewName) && NewName.Trim().Length <= 60 && NameIsFree(NewName);

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private Task AddAsync() => RunAsync(async () =>
    {
        var category = await _vault.CreateCategoryAsync(NewName.Trim());
        NewName = "";

        // Se inserta en orden alfabético
        var row = CreateRow(category);
        int index = Rows.TakeWhile(r => string.Compare(r.Category.Name, category.Name, StringComparison.CurrentCultureIgnoreCase) < 0).Count();
        Rows.Insert(index, row);
        OnPropertyChanged(nameof(HasNoCategories));

        _onCreated(category);
        InfoMessage = $"Categoría “{category.Name}” creada.";
    });

    [RelayCommand]
    private void Close() => _onClosed();

    private CategoryRow CreateRow(VaultCategory category) =>
        new(category, _countFor(category.Id), RenameAsync, DeleteAsync);

    private Task<bool> RenameAsync(CategoryRow row, string newName) => RunWithResultAsync(async () =>
    {
        newName = newName.Trim();
        if (newName.Length is 0 or > 60) throw new InvalidOperationException("El nombre debe tener entre 1 y 60 caracteres.");
        if (!NameIsFree(newName, row.Category.Id)) throw new InvalidOperationException($"Ya existe una categoría “{newName}”.");

        var renamed = await _vault.RenameCategoryAsync(row.Category.Id, newName);
        row.Category = renamed;
        _onRenamed(renamed);
        InfoMessage = $"Categoría renombrada a “{renamed.Name}”.";
    });

    private Task<bool> DeleteAsync(CategoryRow row) => RunWithResultAsync(async () =>
    {
        var affected = _credentialIdsFor(row.Category.Id);
        await _vault.DeleteCategoryAsync(row.Category.Id, affected);

        Rows.Remove(row);
        OnPropertyChanged(nameof(HasNoCategories));
        _onDeleted(row.Category.Id);

        InfoMessage = affected.Count > 0
            ? $"Categoría “{row.Category.Name}” eliminada. Sus {affected.Count} credencial(es) pasaron a “Sin categoría”."
            : $"Categoría “{row.Category.Name}” eliminada.";
    });

    /// <summary>Como RunAsync, pero avisa si terminó bien (la fila sale del modo edición solo entonces).</summary>
    private async Task<bool> RunWithResultAsync(Func<Task> action)
    {
        bool ok = false;
        await RunAsync(async () =>
        {
            try
            {
                await action();
                ok = true;
            }
            catch (InvalidOperationException e)
            {
                ErrorMessage = e.Message; // validación: mensaje tal cual
            }
        });
        return ok;
    }
}

/// <summary>Fila del diálogo: nombre, cantidad de credenciales, renombrar y eliminar (con confirmación).</summary>
public partial class CategoryRow : ObservableObject
{
    private readonly Func<CategoryRow, string, Task<bool>> _rename;
    private readonly Func<CategoryRow, Task<bool>> _delete;

    public CategoryRow(
        VaultCategory category, int count,
        Func<CategoryRow, string, Task<bool>> rename, Func<CategoryRow, Task<bool>> delete)
    {
        Category = category;
        Count = count;
        EditName = category.Name;
        _rename = rename;
        _delete = delete;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name))]
    public partial VaultCategory Category { get; set; }

    public string Name => Category.Name;

    public int Count { get; }

    public string CountText => Count switch
    {
        0 => "Sin credenciales",
        1 => "1 credencial",
        _ => $"{Count} credenciales"
    };

    [ObservableProperty]
    public partial bool IsEditing { get; set; }

    [ObservableProperty]
    public partial string EditName { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteText))]
    public partial bool IsConfirmingDelete { get; set; }

    public string DeleteText => IsConfirmingDelete
        ? (Count > 0 ? $"¿Seguro? {Count} pasan a Sin categoría" : "¿Seguro?")
        : "Eliminar";

    [RelayCommand]
    private void StartEdit()
    {
        EditName = Category.Name;
        IsConfirmingDelete = false;
        IsEditing = true;
    }

    [RelayCommand]
    private void CancelEdit() => IsEditing = false;

    [RelayCommand]
    private async Task SaveEdit()
    {
        if (EditName.Trim() == Category.Name)
        {
            IsEditing = false;
            return;
        }
        if (await _rename(this, EditName)) IsEditing = false;
    }

    [RelayCommand]
    private async Task Delete()
    {
        if (!IsConfirmingDelete)
        {
            IsConfirmingDelete = true; // primer clic: pide confirmación
            return;
        }
        await _delete(this);
    }
}
