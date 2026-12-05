using System.Windows;
using System.Windows.Controls;
using Theseus.Model.Projects;

namespace Theseus.App.Controls;

/// <summary>
/// The status bar down the left edge of a phase or objective row, in its state's chip colour from the state colour
/// dictionaries. It adds to the state word beside the title and never replaces it.
/// </summary>
public sealed class StateBar : Border
{
    /// <summary>What the bar shows.</summary>
    public static readonly DependencyProperty MarkProperty = DependencyProperty.Register(nameof(Mark), typeof(RollupMark),
        typeof(StateBar), new PropertyMetadata(RollupMark.NoState, (bar, _) => ((StateBar)bar).Colour()));

    /// <summary>Creates the bar, about 4 px wide.</summary>
    public StateBar()
    {
        Width = 4;
        CornerRadius = new CornerRadius(2);
        Focusable = false;
        IsHitTestVisible = false;
        Colour();
    }

    /// <summary>What the bar shows.</summary>
    public RollupMark Mark
    {
        get => (RollupMark)GetValue(MarkProperty);
        set => SetValue(MarkProperty, value);
    }

    private void Colour() => SetResourceReference(BackgroundProperty, new StateBarColour(Mark).Key);
}
