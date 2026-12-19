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
/// - Opcionalmente se oculta el texto y el icono de la barra (<c>hideCaption</c>): el título de la
///   ventana se sigue usando en la barra de tareas y en Alt+Tab. La esquina donde estaba el icono
///   se comporta como barra normal (arrastrar, doble clic = maximizar) en vez de abrir el menú del
///   sistema o cerrar con doble clic; ese menú sigue con clic derecho en la barra o Alt+Espacio.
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

    // SetWindowThemeAttribute: qué partes de la barra no dibuja Windows
    private const int WtaNonClient = 1;
    private const uint WtncaNoDrawCaption = 0x1;
    private const uint WtncaNoDrawIcon = 0x2;

    // Marco tipo diálogo + sin icono pequeño: no se dibuja el icono.
    // El icono grande no se toca: es el que usan la barra de tareas y Alt+Tab.
    private const int GwlExStyle = -20;
    private const long WsExDlgModalFrame = 0x00000001;
    private const uint WmSetIcon = 0x0080;
    private static readonly IntPtr IconSmall = IntPtr.Zero; // ICON_SMALL = 0

    // Redibujar el marco para que los cambios se vean de inmediato
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;

    // Mensajes que se interceptan para que la esquina del icono sea barra normal
    private const int GwlpWndProc = -4;
    private const uint WmNcHitTest = 0x0084;
    private const uint WmNcLButtonDown = 0x00A1;
    private const uint WmNcLButtonDblClk = 0x00A3;
    private const uint WmSysCommand = 0x0112;
    private const int ScMouseMenu = 0xF090; // menú del sistema abierto con clic en el icono
    private const int HtCaption = 2;
    private const int HtSysMenu = 3;

    private delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    /// <summary>En un campo estático para que el recolector no libere el delegado mientras Windows lo usa.</summary>
    private static readonly WndProc TitleBarProc = OnWindowMessage;

    /// <summary>Procedimiento original de la ventana (el de Avalonia); todo lo demás se le pasa a él.</summary>
    private static IntPtr _originalProc;

    [StructLayout(LayoutKind.Sequential)]
    private struct WtaOptions
    {
        public uint Flags;
        public uint Mask;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll")]
    private static extern int SetWindowThemeAttribute(IntPtr hwnd, int attribute, ref WtaOptions options, uint size);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
    private static extern IntPtr CallWindowProc(IntPtr previous, IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    /// <param name="hideCaption">
    /// true = sin texto ni icono en la barra (siguen en la barra de tareas). Pensado para la ventana
    /// principal (una sola), no para los diálogos.
    /// </param>
    public static void Apply(Window window, bool hideCaption = false)
    {
        if (!OperatingSystem.IsWindows()) return;

        IntPtr handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero) return;

        int enabled = 1;
        DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));

        SetColor(handle, DwmwaCaptionColor, Caption);
        SetColor(handle, DwmwaTextColor, Text);
        SetColor(handle, DwmwaBorderColor, Border);

        if (!hideCaption) return;

        var options = new WtaOptions
        {
            Flags = WtncaNoDrawCaption | WtncaNoDrawIcon,
            Mask = WtncaNoDrawCaption | WtncaNoDrawIcon
        };
        SetWindowThemeAttribute(handle, WtaNonClient, ref options, (uint)Marshal.SizeOf<WtaOptions>());

        long exStyle = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
        SetWindowLongPtr(handle, GwlExStyle, new IntPtr(exStyle | WsExDlgModalFrame));
        SendMessage(handle, WmSetIcon, IconSmall, IntPtr.Zero);

        // Se intercepta directo en Windows (sin depender de Avalonia), una sola vez
        if (_originalProc == IntPtr.Zero)
            _originalProc = SetWindowLongPtr(handle, GwlpWndProc, Marshal.GetFunctionPointerForDelegate(TitleBarProc));

        // Sin esto el cambio de marco no se ve hasta el siguiente repintado
        SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0,
            SwpNoSize | SwpNoMove | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
    }

    /// <summary>
    /// La esquina del icono se trata como barra de título en los tres puntos donde Windows decide
    /// abrir el menú: la prueba de posición, el clic/doble clic y el comando del menú con el mouse.
    /// </summary>
    private static IntPtr OnWindowMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case WmNcHitTest:
            {
                IntPtr result = CallWindowProc(_originalProc, hwnd, msg, wParam, lParam);
                return result == HtSysMenu ? HtCaption : result;
            }

            case WmNcLButtonDown or WmNcLButtonDblClk when wParam == HtSysMenu:
                return CallWindowProc(_originalProc, hwnd, msg, HtCaption, lParam);

            case WmSysCommand when ((int)wParam & 0xFFF0) == ScMouseMenu:
                return IntPtr.Zero; // no se abre el menú con clic izquierdo
        }

        return CallWindowProc(_originalProc, hwnd, msg, wParam, lParam);
    }

    /// <summary>DWM espera COLORREF: 0x00BBGGRR.</summary>
    private static void SetColor(IntPtr handle, int attribute, Color color)
    {
        int colorRef = color.R | (color.G << 8) | (color.B << 16);
        DwmSetWindowAttribute(handle, attribute, ref colorRef, sizeof(int));
    }
}