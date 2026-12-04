using System.Windows;
using System.Windows.Input;

namespace Theseus.App.Controls;

/// <summary>
/// Keeps a press on read-only text to the text: once the box has begun its selection, the press is marked handled, so the
/// click, double-click or drag of a row or box the text sits in does not also run.
/// </summary>
public static class ReadTextPress
{
    /// <summary>Marks a text box whose presses select its text and go no further.</summary>
    public static readonly DependencyProperty KeepsToItselfProperty = DependencyProperty.RegisterAttached(
        "KeepsToItself", typeof(bool), typeof(ReadTextPress), new PropertyMetadata(false, OnKeepsToItselfChanged));

    /// <summary>Gets <see cref="KeepsToItselfProperty"/>.</summary>
    public static bool GetKeepsToItself(DependencyObject element) => (bool)element.GetValue(KeepsToItselfProperty);

    /// <summary>Sets <see cref="KeepsToItselfProperty"/>.</summary>
    public static void SetKeepsToItself(DependencyObject element, bool value) => element.SetValue(KeepsToItselfProperty, value);

    private static void OnKeepsToItselfChanged(DependencyObject element, DependencyPropertyChangedEventArgs change)
    {
        if (element is not UIElement box)
        {
            return;
        }

        box.RemoveHandler(UIElement.MouseDownEvent, (MouseButtonEventHandler)OnPress);

        if (change.NewValue is true)
        {
            box.AddHandler(UIElement.MouseDownEvent, (MouseButtonEventHandler)OnPress, handledEventsToo: true);
        }
    }

    private static void OnPress(object sender, MouseButtonEventArgs e) => e.Handled = true;
}
