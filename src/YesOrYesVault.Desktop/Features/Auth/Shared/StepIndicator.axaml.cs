using Avalonia;
using Avalonia.Controls;

namespace YesOrYesVault.Desktop.Features.Auth.Shared;

/// <summary>
/// Indicador de los 4 pasos del registro. Los pasos anteriores a <see cref="CurrentStep"/> salen
/// con palomita, el actual en rosa y los siguientes en gris.
/// </summary>
public partial class StepIndicator : UserControl
{
    public static readonly StyledProperty<int> CurrentStepProperty =
        AvaloniaProperty.Register<StepIndicator, int>(nameof(CurrentStep), defaultValue: 1);

    public StepIndicator()
    {
        InitializeComponent();
        Apply(CurrentStep);
    }

    public int CurrentStep
    {
        get => GetValue(CurrentStepProperty);
        set => SetValue(CurrentStepProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CurrentStepProperty) Apply(CurrentStep);
    }

    private void Apply(int current)
    {
        Border[] steps = [Step1, Step2, Step3, Step4];
        TextBlock[] labels = [Label1, Label2, Label3, Label4];
        TextBlock[] numbers = [Number1, Number2, Number3, Number4];
        Control[] checks = [Check1, Check2, Check3, Check4];
        Border[] lines = [Line1, Line2, Line3];

        for (int i = 0; i < 4; i++)
        {
            int step = i + 1;
            bool done = step < current;
            bool isCurrent = step == current;

            steps[i].Classes.Set("done", done);
            steps[i].Classes.Set("current", isCurrent);
            labels[i].Classes.Set("done", done);
            labels[i].Classes.Set("current", isCurrent);
            numbers[i].IsVisible = !done;
            checks[i].IsVisible = done;

            if (i < lines.Length) lines[i].Classes.Set("done", step < current);
        }
    }
}
