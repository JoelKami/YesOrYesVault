using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Core.Vault;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Vault.Personal.Editor;

/// <summary>Opción del selector de categoría. Id null = "Sin categoría".</summary>
public sealed record CategoryOption(string? Id, string Name);

/// <summary>Crear, ver, editar y eliminar una credencial.</summary>
public partial class CredentialEditorViewModel : ViewModelBase
{
    private readonly PersonalVault _vault;
    private readonly ClipboardService _clipboard;
    private readonly Action<VaultCredential> _onSaved;
    private readonly Action<string> _onDeleted;
    private readonly Action _onClosed;
    private VaultCredential? _existing;

    public CredentialEditorViewModel(
        PersonalVault vault,
        ClipboardService clipboard,
        IEnumerable<VaultCategory> categories,
        VaultCredential? existing,
        string? defaultCategoryId,
        Action<VaultCredential> onSaved,
        Action<string> onDeleted,
        Action onClosed)
    {
        _vault = vault;
        _clipboard = clipboard;
        _existing = existing;
        _onSaved = onSaved;
        _onDeleted = onDeleted;
        _onClosed = onClosed;

        Categories = [new CategoryOption(null, "Sin categoría"),
                      .. categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
                                   .Select(c => new CategoryOption(c.Id, c.Name))];

        var data = existing?.Data;
        Title = data?.Title ?? "";
        Username = data?.Username ?? "";
        Password = data?.Password ?? "";
        Url = data?.Url ?? "";
        Notes = data?.Notes ?? "";

        string? categoryId = existing is not null ? existing.CategoryId : defaultCategoryId;
        SelectedCategory = Categories.FirstOrDefault(c => c.Id == categoryId) ?? Categories[0];
    }

    public IReadOnlyList<CategoryOption> Categories { get; }

    public bool IsNew => _existing is null;

    public string Header => IsNew ? "Nueva credencial" : "Credencial";

    public string? LastUpdated =>
        _existing is null ? null : $"Última modificación: {_existing.UpdatedAt.ToLocalTime():dd/MM/yyyy HH:mm}";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string Username { get; set; }

    [ObservableProperty]
    public partial string Password { get; set; }

    [ObservableProperty]
    public partial string Url { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; }

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial bool IsPasswordVisible { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteButtonText))]
    public partial bool IsConfirmingDelete { get; set; }

    public string DeleteButtonText => IsConfirmingDelete ? "¿Seguro? Clic para eliminar" : "Eliminar";

    // ─── Guardar / eliminar ──────────────────────────────────────────────────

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
    private void GeneratePassword()
    {
        Password = PasswordGenerator.Generate();
        IsPasswordVisible = true;
        InfoMessage = "Contraseña generada. Falta guardar.";
    }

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
