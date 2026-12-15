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
        Action<VaultCategory>? onCategoryCreated = null)
    {
        _vault = vault;
        _clipboard = clipboard;
        _existing = existing;
        _onSaved = onSaved;
        _onDeleted = onDeleted;
        _onClosed = onClosed;
        _onCategoryCreated = onCategoryCreated;

        Categories = [new CategoryOption(null, "Sin categoría"),
                      .. categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
                                   .Select(c => new CategoryOption(c.Id, c.Name))];

        var data = existing?.Data;
        Title = data?.Title ?? "";
        Username = data?.Username ?? "";
        Password = data?.Password ?? "";
        Url = data?.Url ?? "";
        Notes = data?.Notes ?? "";
        NewCategoryName = "";

        string? categoryId = existing is not null ? existing.CategoryId : defaultCategoryId;
        SelectedCategory = Categories.FirstOrDefault(c => c.Id == categoryId) ?? Categories[0];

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
    public partial string Username { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Strength), nameof(HasStrength), nameof(StrengthText),
        nameof(StrengthBrush), nameof(StrengthSegments))]
    public partial string Password { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewDomain))]
    public partial string Url { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; }

    [ObservableProperty]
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

    // ─── Categoría nueva desde el formulario ─────────────────────────────────

    [ObservableProperty]
    public partial bool IsAddingCategory { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmNewCategoryCommand))]
    public partial string NewCategoryName { get; set; }

    [RelayCommand]
    private void StartNewCategory()
    {
        NewCategoryName = "";
        IsAddingCategory = true;
    }

    [RelayCommand]
    private void CancelNewCategory() => IsAddingCategory = false;

    private bool CanConfirmNewCategory() => !string.IsNullOrWhiteSpace(NewCategoryName);

    [RelayCommand(CanExecute = nameof(CanConfirmNewCategory))]
    private Task ConfirmNewCategoryAsync() => RunAsync(async () =>
    {
        var created = await _vault.CreateCategoryAsync(NewCategoryName.Trim());
        var option = new CategoryOption(created.Id, created.Name);
        Categories.Add(option);
        SelectedCategory = option;
        IsAddingCategory = false;
        _onCategoryCreated?.Invoke(created);
    }, busyMessage: "Creando la categoría…");

    // ─── Guardar / eliminar ──────────────────────────────────────────────────

    [ObservableProperty]
    public partial bool IsPasswordVisible { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteButtonText))]
    public partial bool IsConfirmingDelete { get; set; }

    public string DeleteButtonText => IsConfirmingDelete ? "¿Seguro? Clic para eliminar" : "Eliminar credencial";

    private bool CanSave() => !string.IsNullOrWhiteSpace(Title);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => RunAsync(async () =>
    {
        var data = new CredentialData(Title.Trim(), Username.Trim(), Password, Url.Trim(), Notes);
        var saved = await _vault.SaveCredentialAsync(_existing?.Id, SelectedCategory?.Id, data);

        _existing = saved;
        OnPropertyChanged(nameof(IsNew));
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(LastUpdated));
        OnPropertyChanged(nameof(LastUpdatedShort));
        DeleteCommand.NotifyCanExecuteChanged();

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
