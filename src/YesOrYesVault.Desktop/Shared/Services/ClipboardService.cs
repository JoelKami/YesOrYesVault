using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace YesOrYesVault.Desktop.Shared.Services;

/// <summary>
/// Portapapeles para datos sensibles: lo copiado se borra solo después de un tiempo.
/// Se conecta a la ventana principal al arrancar la app (ver App.axaml.cs).
/// </summary>
public sealed class ClipboardService
{
    public static readonly TimeSpan DefaultClearDelay = TimeSpan.FromSeconds(30);

    private TopLevel? _topLevel;
    private int _version;

    public void Attach(TopLevel topLevel) => _topLevel = topLevel;

    /// <summary>
    /// Copia el texto y programa su borrado. Si se copia otra cosa desde la app antes de que
    /// se cumpla el tiempo, solo cuenta la última copia.
    /// </summary>
    public async Task CopySensitiveAsync(string text, TimeSpan? clearAfter = null)
    {
        var clipboard = _topLevel?.Clipboard;
        if (clipboard is null) return;

        await clipboard.SetTextAsync(text);

        int version = ++_version;
        _ = ClearLaterAsync(version, clearAfter ?? DefaultClearDelay); // no se espera: el comando termina al copiar
    }

    private async Task ClearLaterAsync(int version, TimeSpan delay)
    {
        await Task.Delay(delay);

        // Solo se borra si no hubo otra copia desde la app mientras tanto
        if (version == _version && _topLevel?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(string.Empty);
    }
}
