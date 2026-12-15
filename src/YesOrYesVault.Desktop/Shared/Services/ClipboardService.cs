using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace YesOrYesVault.Desktop.Shared.Services;

/// <summary>
/// Portapapeles para datos sensibles: lo copiado se borra solo después de un tiempo y, en Windows,
/// no entra al historial del portapapeles (Win+V). Al cerrar la ventana, si quedó algo copiado
/// pendiente de borrar, se borra en ese momento (ver App.axaml.cs).
/// Se conecta a la ventana principal al arrancar la app.
/// </summary>
public sealed class ClipboardService
{
    public static readonly TimeSpan DefaultClearDelay = TimeSpan.FromSeconds(30);

    private TopLevel? _topLevel;
    private int _version;
    private bool _pendingClear;

    public void Attach(TopLevel topLevel) => _topLevel = topLevel;

    /// <summary>
    /// Copia el texto y programa su borrado. Si se copia otra cosa desde la app antes de que
    /// se cumpla el tiempo, solo cuenta la última copia.
    /// </summary>
    public async Task CopySensitiveAsync(string text, TimeSpan? clearAfter = null)
    {
        if (_topLevel is null) return;

        if (!TrySetNative(text))
        {
            if (_topLevel.Clipboard is not { } clipboard) return;
            await clipboard.SetTextAsync(text);
        }

        int version = ++_version;
        _pendingClear = true;
        _ = ClearLaterAsync(version, clearAfter ?? DefaultClearDelay); // no se espera: el comando termina al copiar
    }

    /// <summary>
    /// Borra ya lo último que copió la app, si todavía no se había borrado. Es síncrono para poder
    /// llamarse al cerrar la ventana; si se copió algo fuera de la app después, no se toca.
    /// </summary>
    public void ClearNowIfPending()
    {
        if (!_pendingClear) return;
        _pendingClear = false;
        _version++; // cancela el borrado programado

        if (!TryClearNative())
            _ = _topLevel?.Clipboard?.SetTextAsync(string.Empty); // fuera de Windows: mejor esfuerzo
    }

    private async Task ClearLaterAsync(int version, TimeSpan delay)
    {
        await Task.Delay(delay);

        // Solo se borra si no hubo otra copia desde la app mientras tanto
        if (version != _version || !_pendingClear) return;
        _pendingClear = false;

        if (!TryClearNative() && _topLevel?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(string.Empty);
    }

    private IntPtr WindowHandle => _topLevel?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    private bool TrySetNative(string text) =>
        OperatingSystem.IsWindows() && WindowHandle != IntPtr.Zero
        && WindowsClipboard.TrySetSensitiveText(WindowHandle, text);

    private bool TryClearNative() =>
        OperatingSystem.IsWindows() && WindowHandle != IntPtr.Zero
        && WindowsClipboard.TryClear(WindowHandle);
}
