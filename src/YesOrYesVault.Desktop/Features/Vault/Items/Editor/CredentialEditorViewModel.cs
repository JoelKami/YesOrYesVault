using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Core.Vault;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Items.Editor;

/// <summary>Opción del selector de categoría. Id null = "Sin categoría".</summary>
public sealed record CategoryOption(string? Id, string Name);

/// <summary>
/// Crear, ver, editar y eliminar una credencial. La vista tiene dos diseños con este mismo
/// ViewModel: una columna con vista previa (crear) y vista previa lateral (editar).
/// </summary>
public partial class CredentialEditorViewModel : ViewModelBase
{
    // Colores del medidor de fuerza (paleta Yes or Yes)
    private static readonly IBrush EmptySegment = new SolidColorBrush(Color.Parse("#2E2840"));
    private static readonly IBrush WeakBrush = new SolidColorBrush(Color.Parse("#E0656B"));
    private static readonly IBrush FairBrush = new SolidColorBrush(Color.Parse("#E8B65E"));
    private static readonly IBrush StrongBrush = new SolidColorBrush(Color.Parse("#4FB3AC"));
    private static readonly IBrush UnbreakableBrush = new SolidColorBrush(Color.Parse("#D65A8B"));

    private readonly OpenedVault _vault;
    private readonly ClipboardService _clipboard;
    private readonly Action<VaultCredential> _onSaved;
    private readonly Action<string> _onDeleted;
    private readonly Action _onClosed;
    private readonly Action<VaultCategory>? _onCategoryCreated;
    private readonly Action<VaultCredential>? _onUpdated;
    private VaultCredential? _existing;

    public CredentialEditorViewModel(
        OpenedVault vault,
        ClipboardService clipboard,
        IEnumerable<VaultCategory> categories,
        VaultCredential? existing,
        string? defaultCategoryId,
        Action<VaultCredential> onSaved,
        Action<string> onDeleted,
        Action onClosed,
        Action<VaultCategory>? onCategoryCreated = null,
        Action<VaultCredential>? onUpdated = null)
    {
        _vault = vault;
        _clipboard = clipboard;
        _existing = existing;
        _onSaved = onSaved;
        _onDeleted = onDeleted;
        _onClosed = onClosed;
        _onCategoryCreated = onCategoryCreated;
        _onUpdated = onUpdated;

        Categories = [new CategoryOption(null, "Sin categoría"),
                      .. categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
                                   .Select(c => new CategoryOption(c.Id, c.Name))];

        var data = existing?.Data;
        Title = data?.Title ?? "";
        Username = data?.Username ?? "";
        Password = data?.Password ?? "";
        Url = data?.Url ?? "";
        Notes = data?.Notes ?? "";
        CategorySearch = "";

        string? categoryId = existing is not null ? existing.CategoryId : defaultCategoryId;
        SelectedCategory = Categories.FirstOrDefault(c => c.Id == categoryId) ?? Categories[0];

        LoadHistory();

        GeneratorLength = PasswordGenerator.DefaultLength;
        UseUppercase = UseLowercase = UseDigits = UseSymbols = AvoidAmbiguous = true;
    }

    public System.Collections.ObjectModel.ObservableCollection<CategoryOption> Categories { get; }

    public bool IsNew => _existing is null;

    public string Header => IsNew ? "Nueva credencial" : "Editar credencial";

    public string VaultName => _vault.Name;

    public string? LastUpdated =>
        _existing is null ? null : $"Última modificación: {_existing.UpdatedAt.ToLocalTime():dd/MM/yyyy HH:mm}";

    public string LastUpdatedShort =>
        _existing is null ? "—" : _existing.UpdatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    // ─── Campos ──────────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(Initial), nameof(PreviewTitle))]
    public partial string Title { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Username { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(Strength), nameof(HasStrength), nameof(StrengthText),
        nameof(StrengthBrush), nameof(StrengthSegments))]
    public partial string Password { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(PreviewDomain))]
    public partial string Url { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Notes { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(CategoryName))]
    public partial CategoryOption? SelectedCategory { get; set; }

    public string CategoryName => SelectedCategory?.Name ?? "Sin categoría";

    // ─── Vista previa en vivo ────────────────────────────────────────────────

    public string Initial => string.IsNullOrWhiteSpace(Title) ? "?" : Title.Trim()[..1].ToUpperInvariant();

    public string PreviewTitle => string.IsNullOrWhiteSpace(Title) ? "Sin nombre" : Title.Trim();

    /// <summary>Dominio limpio del URL (sin https:// ni www.), o una pista si aún no hay.</summary>
    public string PreviewDomain
    {
        get
        {
            string url = Url.Trim();
            if (url.Length == 0) return "Sin sitio web";
            if (!url.Contains("://")) url = "https://" + url;

            return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Host.Length > 0
                ? (uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host)
                : Url.Trim();
        }
    }

    // ─── Fuerza de la contraseña ─────────────────────────────────────────────

    public PasswordStrengthResult Strength => PasswordStrength.Evaluate(Password);

    public bool HasStrength => Strength.Score > 0;

    public string StrengthText => HasStrength ? $"{Strength.Label} · {Strength.Detail}" : "";

    public IBrush StrengthBrush => Strength.Score switch
    {
        1 => WeakBrush,
        2 => FairBrush,
        6 => UnbreakableBrush,
        _ => StrongBrush
    };

    /// <summary>Los 6 segmentos del medidor: encendidos según el nivel.</summary>
    public IReadOnlyList<IBrush> StrengthSegments =>
        Enumerable.Range(1, 6).Select(i => i <= Strength.Score ? StrengthBrush : EmptySegment).ToList();

    // ─── Generador ───────────────────────────────────────────────────────────

    [ObservableProperty]
    public partial bool IsGeneratorOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GeneratorLengthText))]
    public partial double GeneratorLength { get; set; }

    public string GeneratorLengthText => ((int)GeneratorLength).ToString();

    [ObservableProperty]
    public partial bool UseUppercase { get; set; }

    [ObservableProperty]
    public partial bool UseLowercase { get; set; }

    [ObservableProperty]
    public partial bool UseDigits { get; set; }

    [ObservableProperty]
    public partial bool UseSymbols { get; set; }

    [ObservableProperty]
    public partial bool AvoidAmbiguous { get; set; }

    // Al cambiar una opción con el generador abierto, se genera otra con las opciones nuevas
    partial void OnGeneratorLengthChanged(double value) => RegenerateIfOpen();
    partial void OnUseUppercaseChanged(bool value) => RegenerateIfOpen();
    partial void OnUseLowercaseChanged(bool value) => RegenerateIfOpen();
    partial void OnUseDigitsChanged(bool value) => RegenerateIfOpen();
    partial void OnUseSymbolsChanged(bool value) => RegenerateIfOpen();
    partial void OnAvoidAmbiguousChanged(bool value) => RegenerateIfOpen();

    private PasswordOptions CurrentOptions => new(
        Math.Clamp((int)GeneratorLength, PasswordGenerator.MinLength, PasswordGenerator.MaxLength),
        UseUppercase, UseLowercase, UseDigits, UseSymbols, AvoidAmbiguous);

    /// <summary>Primer clic: abre las opciones y genera. Siguientes: genera otra.</summary>
    [RelayCommand]
    private void GeneratePassword()
    {
        IsGeneratorOpen = true;
        Regenerate();
    }

    [RelayCommand]
    private void CloseGenerator() => IsGeneratorOpen = false;

    private void RegenerateIfOpen()
    {
        if (IsGeneratorOpen) Regenerate();
    }

    private void Regenerate()
    {
        var options = CurrentOptions;
        if (!options.HasAnySet)
        {
            ErrorMessage = "Hay que dejar al menos un tipo de carácter.";
            return;
        }

        Password = PasswordGenerator.Generate(options);
        IsPasswordVisible = true;
        ErrorMessage = null;
        InfoMessage = "Contraseña generada. Falta guardar.";
    }

    // ─── Selector de categoría con búsqueda ──────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCreateCategoryFromSearch), nameof(CreateCategoryFromSearchText))]
    public partial string CategorySearch { get; set; }

    public System.Collections.ObjectModel.ObservableCollection<CategoryOption> CategoryResults { get; } = [];

    [ObservableProperty]
    public partial CategoryOption? CategoryHighlight { get; set; }

    partial void OnCategorySearchChanged(string value) => UpdateCategoryResults();

    /// <summary>Se puede crear si se escribió algo y no existe una categoría con ese nombre exacto.</summary>
    public bool CanCreateCategoryFromSearch =>
        !string.IsNullOrWhiteSpace(CategorySearch)
        && !Categories.Any(c => c.Id is not null
                                && string.Equals(c.Name, CategorySearch.Trim(), StringComparison.CurrentCultureIgnoreCase));

    public string CreateCategoryFromSearchText => $"+ Crear “{CategorySearch.Trim()}”";

    /// <summary>Al abrir: búsqueda vacía y la categoría actual resaltada.</summary>
    public void ResetCategoryPicker()
    {
        CategorySearch = "";
        UpdateCategoryResults();
        CategoryHighlight = CategoryResults.FirstOrDefault(c => c.Id == SelectedCategory?.Id) ?? CategoryResults.FirstOrDefault();
    }

    private void UpdateCategoryResults()
    {
        string search = CategorySearch.Trim();
        var compare = CultureInfo.CurrentCulture.CompareInfo;

        CategoryResults.Clear();
        foreach (var option in Categories)
        {
            // Sin distinguir mayúsculas ni acentos
            if (search.Length == 0
                || compare.IndexOf(option.Name, search, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
                CategoryResults.Add(option);
        }

        CategoryHighlight = CategoryResults.FirstOrDefault();
    }

    public void MoveCategoryHighlight(int delta)
    {
        if (CategoryResults.Count == 0) return;
        int index = CategoryHighlight is null ? -1 : CategoryResults.IndexOf(CategoryHighlight);
        CategoryHighlight = CategoryResults[Math.Clamp(index + delta, 0, CategoryResults.Count - 1)];
    }

    /// <summary>Enter o clic: elige la resaltada; si no hay resultados, crea la categoría. True = cerrar el menú.</summary>
    public bool PickCategoryHighlighted()
    {
        if (CategoryHighlight is not null)
        {
            SelectedCategory = CategoryHighlight;
            return true;
        }

        if (CanCreateCategoryFromSearch)
        {
            CreateCategoryFromSearchCommand.Execute(null);
            return true;
        }

        return false;
    }

    [RelayCommand]
    private Task CreateCategoryFromSearchAsync() => RunAsync(async () =>
    {
        if (!CanCreateCategoryFromSearch) return;
        var created = await _vault.CreateCategoryAsync(CategorySearch.Trim());

        // Se inserta en orden alfabético, después de "Sin categoría"
        var option = new CategoryOption(created.Id, created.Name);
        int index = 1 + Categories.Skip(1)
            .TakeWhile(c => string.Compare(c.Name, created.Name, StringComparison.CurrentCultureIgnoreCase) < 0).Count();
        Categories.Insert(index, option);

        SelectedCategory = option;
        _onCategoryCreated?.Invoke(created);
        InfoMessage = $"Categoría “{created.Name}” creada.";
    }, busyMessage: "Creando la categoría…");

    // ─── Guardar / eliminar ──────────────────────────────────────────────────

    [ObservableProperty]
    public partial bool IsPasswordVisible { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteButtonText))]
    public partial bool IsConfirmingDelete { get; set; }

    public string DeleteButtonText => IsConfirmingDelete ? "¿Seguro? Clic para eliminar" : "Eliminar credencial";

    /// <summary>
    /// Al crear basta con el nombre; al editar, además debe haber algo distinto a lo guardado.
    /// Se compara igual que como se guarda (recortando espacios donde aplica).
    /// </summary>
    private bool CanSave() => !string.IsNullOrWhiteSpace(Title) && (IsNew || HasChanges());
    private bool HasChanges()
    {
        if (_existing is not { } saved) return true;

        var d = saved.Data;
        return Title.Trim() != d.Title
            || Username.Trim() != d.Username
            || Password != d.Password
            || Url.Trim() != d.Url
            || Notes != d.Notes
            || SelectedCategory?.Id != saved.CategoryId;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => RunAsync(async () =>
    {
        var data = new CredentialData(Title.Trim(), Username.Trim(), Password, Url.Trim(), Notes);
        var saved = await _vault.SaveCredentialAsync(_existing?.Id, SelectedCategory?.Id, data, previous: _existing);

        _existing = saved;
        OnPropertyChanged(nameof(IsNew));
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(LastUpdated));
        OnPropertyChanged(nameof(LastUpdatedShort));
        DeleteCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        LoadHistory();

        _onSaved(saved);
        InfoMessage = "Guardado y cifrado ✓";
    }, busyMessage: "Cifrando y guardando…");

    private bool CanDelete() => !IsNew;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        if (!IsConfirmingDelete)
        {
            IsConfirmingDelete = true; // primer clic: pide confirmación
            return;
        }

        string id = _existing!.Id;
        await RunAsync(async () =>
        {
            await _vault.DeleteCredentialAsync(id);
            _onDeleted(id);
        }, busyMessage: "Eliminando…");
        IsConfirmingDelete = false;
    }

    [RelayCommand]
    private void CancelDelete() => IsConfirmingDelete = false;

    [RelayCommand]
    private void Close() => _onClosed();

    // ─── Historial de versiones ──────────────────────────────────────────────

    public System.Collections.ObjectModel.ObservableCollection<CredentialVersionRow> HistoryRows { get; } = [];

    public bool HasHistory => HistoryRows.Count > 0;

    public string HistoryCountText => HistoryRows.Count switch
    {
        0 => "Sin versiones anteriores",
        1 => "1 versión anterior",
        var n => $"{n} versiones anteriores"
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HistoryToggleText))]
    public partial bool IsHistoryOpen { get; set; }

    public string HistoryToggleText => IsHistoryOpen ? "Ocultar" : "Mostrar";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClearHistoryText))]
    public partial bool IsConfirmingClearHistory { get; set; }

    public string ClearHistoryText => IsConfirmingClearHistory ? "¿Seguro? Clic para borrar" : "Borrar historial";

    [RelayCommand]
    private void ToggleHistory() => IsHistoryOpen = !IsHistoryOpen;

    [RelayCommand]
    private void CancelClearHistory() => IsConfirmingClearHistory = false;

    /// <summary>Arma las filas: cada versión se compara con la que la siguió para decir qué cambió.</summary>
    private void LoadHistory()
    {
        HistoryRows.Clear();
        if (_existing?.Data.History is { Count: > 0 } history)
        {
            var newer = CredentialHistory.AsVersion(_existing);
            foreach (var version in history)
            {
                string categoryName = Categories.FirstOrDefault(c => c.Id == version.CategoryId)?.Name ?? "Sin categoría";
                HistoryRows.Add(new CredentialVersionRow(
                    version, CredentialHistory.ChangedFields(version, newer), categoryName,
                    CopyVersionPasswordAsync, RestoreVersion));
                newer = version;
            }
        }

        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(HistoryCountText));
    }

    private async Task CopyVersionPasswordAsync(CredentialVersionRow row)
    {
        if (string.IsNullOrEmpty(row.Version.Password)) return;
        await _clipboard.CopySensitiveAsync(row.Version.Password);
        InfoMessage = "Contraseña anterior copiada. Se borrará del portapapeles en 30 s.";
    }

    /// <summary>
    /// Carga la versión en el formulario; al guardar, la actual pasa al historial (no se pierde nada).
    /// </summary>
    private void RestoreVersion(CredentialVersionRow row)
    {
        var v = row.Version;
        Title = v.Title;
        Username = v.Username;
        Password = v.Password;
        Url = v.Url;
        Notes = v.Notes;
        SelectedCategory = Categories.FirstOrDefault(c => c.Id == v.CategoryId) ?? Categories[0];
        InfoMessage = $"Versión del {v.SavedAt.ToLocalTime():dd/MM/yyyy HH:mm} cargada. Falta guardar para restaurarla.";
    }

    /// <summary>Borra el historial guardado (no toca lo que se esté editando sin guardar).</summary>
    [RelayCommand]
    private async Task ClearHistoryAsync()
    {
        if (_existing is null) return;
        if (!IsConfirmingClearHistory)
        {
            IsConfirmingClearHistory = true; // primer clic: pide confirmación
            return;
        }

        await RunAsync(async () =>
        {
            _existing = await _vault.ClearCredentialHistoryAsync(_existing);
            LoadHistory();
            (_onUpdated ?? _onSaved)(_existing);
            InfoMessage = "Historial borrado.";
        }, busyMessage: "Borrando el historial…");
        IsConfirmingClearHistory = false;
    }

    // ─── Contraseña y portapapeles ───────────────────────────────────────────

    [RelayCommand]
    private void TogglePasswordVisibility() => IsPasswordVisible = !IsPasswordVisible;

    [RelayCommand]
    private async Task CopyUsernameAsync()
    {
        if (string.IsNullOrEmpty(Username)) return;
        await _clipboard.CopySensitiveAsync(Username);
        InfoMessage = "Usuario copiado. Se borrará del portapapeles en 30 s.";
    }

    [RelayCommand]
    private async Task CopyPasswordAsync()
    {
        if (string.IsNullOrEmpty(Password)) return;
        await _clipboard.CopySensitiveAsync(Password);
        InfoMessage = "Contraseña copiada. Se borrará del portapapeles en 30 s.";
    }
}

/// <summary>Fila del historial: una versión anterior con lo que cambió después de ella.</summary>
public partial class CredentialVersionRow : ObservableObject
{
    private readonly Func<CredentialVersionRow, Task> _copyPassword;
    private readonly Action<CredentialVersionRow> _restore;

    public CredentialVersionRow(
        CredentialVersion version, IReadOnlyList<string> changedFields, string categoryName,
        Func<CredentialVersionRow, Task> copyPassword, Action<CredentialVersionRow> restore)
    {
        Version = version;
        ChangedText = changedFields.Count == 0 ? "Sin cambios" : "Cambió: " + string.Join(" · ", changedFields);
        PasswordChanged = changedFields.Contains("Contraseña");
        Detail = $"{version.Title} · {(string.IsNullOrEmpty(version.Username) ? "sin usuario" : version.Username)} · {categoryName}";
        _copyPassword = copyPassword;
        _restore = restore;
    }

    public CredentialVersion Version { get; }

    public string DateText => Version.SavedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    public string ChangedText { get; }

    /// <summary>Datos principales de esa versión (nombre, usuario, categoría).</summary>
    public string Detail { get; }

    /// <summary>Solo se ofrece ver/copiar la contraseña si en esta versión era distinta.</summary>
    public bool PasswordChanged { get; }

    public bool HasPassword => !string.IsNullOrEmpty(Version.Password);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordText), nameof(RevealText))]
    public partial bool IsRevealed { get; set; }

    public string PasswordText => IsRevealed ? Version.Password : new string('•', Math.Min(Version.Password.Length, 16));

    public string RevealText => IsRevealed ? "Ocultar" : "Ver";

    [RelayCommand]
    private void ToggleReveal() => IsRevealed = !IsRevealed;

    [RelayCommand]
    private Task CopyPassword() => _copyPassword(this);

    [RelayCommand]
    private void Restore() => _restore(this);
}
