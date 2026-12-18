using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace YesOrYesVault.Desktop.Shared.Controls;

/// <summary>Un aviso de <see cref="ToastHost"/>: texto, si es error, si sigue en curso y su opacidad (para el desvanecido).</summary>
public sealed partial class ToastItem : ObservableObject
{
    private readonly Action<ToastItem> _dismiss;

    public ToastItem(ViewModelBase source, bool isError, string text, Action<ToastItem> dismiss)
    {
        Source = source;
        IsError = isError;
        Text = text;
        _dismiss = dismiss;
    }

    public ViewModelBase Source { get; }

    public bool IsError { get; }

    public string Text { get; }

    /// <summary>Operación en curso ("Abriendo la bóveda…"): muestra barra de progreso.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCheck))]
    public partial bool IsBusy { get; set; }

    /// <summary>Empieza en 0 y sube a 1 al aparecer; vuelve a 0 al irse (la transición hace el desvanecido).</summary>
    [ObservableProperty]
    public partial double Opacity { get; set; }

    /// <summary>Ya se está desvaneciendo: no se vuelve a procesar.</summary>
    public bool IsClosing { get; set; }

    public bool ShowCheck => !IsError && !IsBusy;

    public bool CanDismiss => true;

    [RelayCommand]
    private void Dismiss() => _dismiss(this);
}
