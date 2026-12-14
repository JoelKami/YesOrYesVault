using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Media;

namespace YesOrYesVault.Desktop.Shell;

/// <summary>
/// Barra de título nativa con los colores de la app, en lugar del color de énfasis de Windows.
/// Se conservan los botones nativos (minimizar, maximizar, cerrar) y el snap de Windows.
///
/// - Modo oscuro de la barra: Windows 10 (20H1) y 11.
/// - Colores personalizados de barra, texto y borde: solo Windows 11. En Windows 10 la llamada
///   falla sin efectos y se queda la barra oscura estándar.
/// </summary>
internal static class WindowsTitleBar
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    public static readonly Color Caption = Color.Parse("#100D16");
    public static readonly Color Text = Color.Parse("#ECE7F2");
    public static readonly Color Border = Color.Parse("#2E2840");

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void Apply(Window window)
    {
        if (!OperatingSystem.IsWindows()) return;

        IntPtr handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero) return;

        int enabled = 1;
        DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));

        SetColor(handle, DwmwaCaptionColor, Caption);
        SetColor(handle, DwmwaTextColor, Text);
        SetColor(handle, DwmwaBorderColor, Border);
    }

    /// <summary>DWM espera COLORREF: 0x00BBGGRR.</summary>
    private static void SetColor(IntPtr handle, int attribute, Color color)
    {
        int colorRef = color.R | (color.G << 8) | (color.B << 16);
        DwmSetWindowAttribute(handle, attribute, ref colorRef, sizeof(int));
    }
}
