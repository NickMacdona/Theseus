using System.Windows;

namespace Theseus.App.Controls.Selection;

/// <summary>How an element's text is copied from a pane: in a form of its own, such as <c>[x]</c> for a ticked box, or not at all.</summary>
public static class CopiedAs
{
    /// <summary>The text copied for the element in place of what it draws.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(CopiedAs), new PropertyMetadata(null));

    /// <summary>Leaves the element and everything in it out of a pane's selection and copy.</summary>
    public static readonly DependencyProperty IsLeftOutProperty = DependencyProperty.RegisterAttached(
        "IsLeftOut", typeof(bool), typeof(CopiedAs), new PropertyMetadata(false));

    /// <summary>Gets <see cref="TextProperty"/>.</summary>
    public static string? GetText(DependencyObject element) => (string?)element.GetValue(TextProperty);

    /// <summary>Sets <see cref="TextProperty"/>.</summary>
    public static void SetText(DependencyObject element, string? value) => element.SetValue(TextProperty, value);

    /// <summary>Gets <see cref="IsLeftOutProperty"/>.</summary>
    public static bool GetIsLeftOut(DependencyObject element) => (bool)element.GetValue(IsLeftOutProperty);

    /// <summary>Sets <see cref="IsLeftOutProperty"/>.</summary>
    public static void SetIsLeftOut(DependencyObject element, bool value) => element.SetValue(IsLeftOutProperty, value);
}
