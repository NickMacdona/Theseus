using System.Windows;
using System.Windows.Media;

namespace Theseus.App.Controls.Selection;

/// <summary>Makes an element a pane whose text is selected and copied as one document: <c>selection:DocumentSelection.IsPane="True"</c>.</summary>
public static class DocumentSelection
{
    /// <summary>Makes the element a pane.</summary>
    public static readonly DependencyProperty IsPaneProperty = DependencyProperty.RegisterAttached(
        "IsPane", typeof(bool), typeof(DocumentSelection), new PropertyMetadata(false, OnIsPaneChanged));

    private static readonly DependencyProperty SelectionProperty = DependencyProperty.RegisterAttached(
        "Selection", typeof(PaneSelection), typeof(DocumentSelection), new PropertyMetadata(null));

    /// <summary>Gets <see cref="IsPaneProperty"/>.</summary>
    public static bool GetIsPane(DependencyObject element) => (bool)element.GetValue(IsPaneProperty);

    /// <summary>Sets <see cref="IsPaneProperty"/>.</summary>
    public static void SetIsPane(DependencyObject element, bool value) => element.SetValue(IsPaneProperty, value);

    /// <summary>The selection of a pane, or none when the element is not one.</summary>
    public static PaneSelection? Of(DependencyObject element) => (PaneSelection?)element.GetValue(SelectionProperty);

    /// <summary>The nearest pane that holds the element, or none.</summary>
    public static FrameworkElement? PaneAround(DependencyObject element)
    {
        for (DependencyObject? at = element; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is FrameworkElement pane && Of(pane) is not null)
            {
                return pane;
            }
        }

        return null;
    }

    private static void OnIsPaneChanged(DependencyObject element, DependencyPropertyChangedEventArgs change)
    {
        if (element is FrameworkElement pane && change.NewValue is true && Of(pane) is null)
        {
            pane.SetValue(SelectionProperty, new PaneSelection(pane));
        }
    }
}
