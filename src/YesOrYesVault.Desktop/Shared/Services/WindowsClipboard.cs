using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace YesOrYesVault.Desktop.Shared.Services;

/// <summary>
/// Acceso directo al portapapeles de Windows (Win32) para datos sensibles.
///
/// Junto con el texto se publican los formatos que Windows reconoce para NO guardarlo en el
/// historial del portapapeles (Win+V) ni sincronizarlo en la nube:
///   · ExcludeClipboardContentFromMonitorProcessing
///   · CanIncludeInClipboardHistory = 0
///   · CanUploadToCloudClipboard   = 0
/// La API de Avalonia no permite agregar esos formatos, por eso se usa Win32.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsClipboard
{
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 0x0002;

    /// <summary>Copia el texto excluido del historial. Devuelve false si no se pudo abrir el portapapeles.</summary>
    public static bool TrySetSensitiveText(IntPtr ownerWindow, string text)
    {
        if (!TryOpen(ownerWindow)) return false;
        try
        {
            if (!EmptyClipboard()) return false;

            // Texto: UTF-16 terminado en \0
            byte[] bytes = new byte[(text.Length + 1) * 2];
            System.Text.Encoding.Unicode.GetBytes(text, 0, text.Length, bytes, 0);
            bool ok = SetData(CfUnicodeText, bytes);
            Array.Clear(bytes);
            if (!ok) return false;

            // Marcas de exclusión (si alguna falla, el texto ya está copiado; solo se pierde la exclusión)
            SetData(RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"), [0]);
            SetData(RegisterClipboardFormat("CanIncludeInClipboardHistory"), BitConverter.GetBytes(0));
            SetData(RegisterClipboardFormat("CanUploadToCloudClipboard"), BitConverter.GetBytes(0));
            return true;
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>Vacía el portapapeles. Devuelve false si no se pudo abrir.</summary>
    public static bool TryClear(IntPtr ownerWindow)
    {
        if (!TryOpen(ownerWindow)) return false;
        try
        {
            return EmptyClipboard();
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>Otra app puede tener el portapapeles abierto un instante: se reintenta unas veces.</summary>
    private static bool TryOpen(IntPtr ownerWindow)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (OpenClipboard(ownerWindow)) return true;
            Thread.Sleep(15);
        }
        return false;
    }

    /// <summary>Copia los bytes a memoria global y se la entrega al portapapeles (que pasa a ser su dueño).</summary>
    private static bool SetData(uint format, byte[] data)
    {
        if (format == 0) return false;

        IntPtr handle = GlobalAlloc(GmemMoveable, (UIntPtr)data.Length);
        if (handle == IntPtr.Zero) return false;

        IntPtr target = GlobalLock(handle);
        if (target == IntPtr.Zero)
        {
            GlobalFree(handle);
            return false;
        }

        try
        {
            Marshal.Copy(data, 0, target, data.Length);
        }
        finally
        {
            GlobalUnlock(handle);
        }

        if (SetClipboardData(format, handle) != IntPtr.Zero) return true;

        GlobalFree(handle); // si falla, la memoria sigue siendo propia
        return false;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "RegisterClipboardFormatW")]
    private static extern uint RegisterClipboardFormat(string lpszFormat);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);
}
