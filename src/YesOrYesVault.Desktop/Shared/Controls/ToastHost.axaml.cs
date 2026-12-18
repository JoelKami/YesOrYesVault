using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace YesOrYesVault.Desktop.Shared.Controls;

/// <summary>
/// Avisos del workspace y de la página abierta, sin encimarse:
/// <list type="bullet">
/// <item>Operación en curso: solo una barra de progreso ligera (los mensajes de "cargando…" no se muestran).</item>
/// <item>Información: no se muestra (el resultado ya se ve en la pantalla).</item>
/// <item>Error: aviso apilado, el más reciente arriba; se desvanece a los <see cref="ErrorDuration"/>
///       o con ✕, y al irse se limpia el mensaje en el ViewModel.</item>
/// </list>
/// </summary>
public partial class ToastHost : UserControl
{
    public static readonly StyledProperty<object?> PrimarySourceProperty =
        AvaloniaProperty.Register<ToastHost, object?>(nameof(PrimarySource));

    public static readonly StyledProperty<object?> SecondarySourceProperty =
        AvaloniaProperty.Register<ToastHost, object?>(nameof(SecondarySource));

    /// <summary>Cuánto se queda un error antes de empezar a desvanecerse.</summary>
    private static readonly TimeSpan ErrorDuration = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(400);
    private const int MaxToasts = 4;

    private readonly ObservableCollection<ToastItem> _toasts = [];
    private readonly Dictionary<(ViewModelBase Source, bool IsError), ToastItem> _active = new();

    public ToastHost()
    {
        InitializeComponent();
        Items.ItemsSource = _toasts;
    }

    public object? PrimarySource
    {
        get => GetValue(PrimarySourceProperty);
        set => SetValue(PrimarySourceProperty, value);
    }

    public object? SecondarySource
    {
        get => GetValue(SecondarySourceProperty);
        set => SetValue(SecondarySourceProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != PrimarySourceProperty && change.Property != SecondarySourceProperty) return;

        if (change.OldValue is ViewModelBase oldVm) Detach(oldVm);
        if (change.NewValue is ViewModelBase newVm) Attach(newVm);
        UpdateLooseProgress();
    }

    // ─── Fuentes ─────────────────────────────────────────────────────────────

    private void Attach(ViewModelBase vm)
    {
        vm.PropertyChanged += OnSourcePropertyChanged;
        Sync(vm, isError: true);
    }

    /// <summary>La pantalla se cerró: sus avisos se quedan hasta que les toque irse.</summary>
    private void Detach(ViewModelBase vm)
    {
        vm.PropertyChanged -= OnSourcePropertyChanged;
        foreach (var key in _active.Keys.Where(k => k.Source == vm).ToList())
            _active.Remove(key);
    }

    private void OnSourcePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ViewModelBase vm) return;

        switch (e.PropertyName)
        {
            case nameof(ViewModelBase.ErrorMessage):
                Sync(vm, isError: true);
                break;
            case nameof(ViewModelBase.IsBusy):
                UpdateLooseProgress();
                break;
        }
    }

    // ─── Avisos ──────────────────────────────────────────────────────────────

    private void Sync(ViewModelBase vm, bool isError)
    {
        string? text = isError ? vm.ErrorMessage : vm.InfoMessage;
        var key = (vm, isError);

        if (_active.TryGetValue(key, out var current))
        {
            if (current.Text == text) return;

            // El mensaje cambió o se limpió: el aviso anterior se queda hasta que venza su tiempo
            _active.Remove(key);
        }

        if (!string.IsNullOrEmpty(text))
        {
            var toast = new ToastItem(vm, isError, text, Dismiss);
            _active[key] = toast;
            _toasts.Insert(0, toast);

            // Los más viejos salen de inmediato si ya hay demasiados
            while (_toasts.Count > MaxToasts) Remove(_toasts[^1]);

            // Se pinta primero con opacidad 0 y luego sube, para que la transición haga el aparecido
            DispatcherTimer.RunOnce(() => { if (!toast.IsClosing) toast.Opacity = 1; }, TimeSpan.FromMilliseconds(16));

            // El tiempo cuenta desde que aparece, termine o no la operación
            DispatcherTimer.RunOnce(() => Dismiss(toast), ErrorDuration);
        }

        UpdateLooseProgress();
    }

    /// <summary>✕ o tiempo vencido: se desvanece y, si la pantalla sigue con ese mismo error, se limpia ahí también.</summary>
    private void Dismiss(ToastItem toast)
    {
        if (toast.IsClosing) return;

        var key = (toast.Source, toast.IsError);
        if (_active.TryGetValue(key, out var current) && current == toast)
        {
            _active.Remove(key);
            toast.Source.ErrorMessage = null;
        }
        FadeOut(toast);
        UpdateLooseProgress();
    }

    private void FadeOut(ToastItem toast)
    {
        if (toast.IsClosing) return;
        toast.IsClosing = true;
        toast.Opacity = 0;
        DispatcherTimer.RunOnce(() => Remove(toast), FadeDuration);
    }

    private void Remove(ToastItem toast)
    {
        toast.IsClosing = true;
        _toasts.Remove(toast);
        foreach (var key in _active.Where(p => p.Value == toast).Select(p => p.Key).ToList())
            _active.Remove(key);
    }

    /// <summary>Barra de progreso: alguna de las dos pantallas tiene una operación en curso.</summary>
    private void UpdateLooseProgress() =>
        LooseProgress.IsVisible = new[] { PrimarySource, SecondarySource }
            .OfType<ViewModelBase>()
            .Any(vm => vm.IsBusy);
}
