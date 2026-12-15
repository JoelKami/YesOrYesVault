using Avalonia;
using Avalonia.Controls;

namespace YesOrYesVault.Desktop.Features.Auth.Shared;

/// <summary>
/// Panel izquierdo de las pantallas de acceso: ícono, lema y una tarjeta por cada factor.
/// En el login, cuando un factor se acepta, su tarjeta se difumina y aparece "Yes!" encima.
/// </summary>
public partial class AuthBrandPanel : UserControl
{
    public static readonly StyledProperty<bool> PasswordAcceptedProperty =
        AvaloniaProperty.Register<AuthBrandPanel, bool>(nameof(PasswordAccepted));

    public static readonly StyledProperty<bool> FingerprintAcceptedProperty =
        AvaloniaProperty.Register<AuthBrandPanel, bool>(nameof(FingerprintAccepted));

    public static readonly StyledProperty<bool> WaitingFingerprintProperty =
        AvaloniaProperty.Register<AuthBrandPanel, bool>(nameof(WaitingFingerprint));

    public AuthBrandPanel()
    {
        InitializeComponent();
    }

    /// <summary>La contraseña maestra fue aceptada.</summary>
    public bool PasswordAccepted
    {
        get => GetValue(PasswordAcceptedProperty);
        set => SetValue(PasswordAcceptedProperty, value);
    }

    /// <summary>La huella abrió la llave de este equipo.</summary>
    public bool FingerprintAccepted
    {
        get => GetValue(FingerprintAcceptedProperty);
        set => SetValue(FingerprintAcceptedProperty, value);
    }

    /// <summary>Windows está pidiendo la huella (resalta su tarjeta).</summary>
    public bool WaitingFingerprint
    {
        get => GetValue(WaitingFingerprintProperty);
        set => SetValue(WaitingFingerprintProperty, value);
    }
}
