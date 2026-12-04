using System.Windows;
using System.Windows.Controls;

namespace Theseus.App.Controls;

/// <summary>
/// Gives the menu of a button drawn in the icon font the text font. A menu inherits its font from the button it opens
/// from, so without this every word in it draws as empty squares.
/// </summary>
public static class IconButtonMenu
{
    /// <summary>Whether the element's menu draws in the text font rather than the element's own.</summary>
    public static readonly DependencyProperty UsesTextFontProperty = DependencyProperty.RegisterAttached(
        "UsesTextFont", typeof(bool), typeof(IconButtonMenu), new PropertyMetadata(false, OnUsesTextFontChanged));

    /// <summary>Gets <see cref="UsesTextFontProperty"/>.</summary>
    public static bool GetUsesTextFont(DependencyObject element) => (bool)element.GetValue(UsesTextFontProperty);

    /// <summary>Sets <see cref="UsesTextFontProperty"/>.</summary>
    public static void SetUsesTextFont(DependencyObject element, bool value) => element.SetValue(UsesTextFontProperty, value);

    /// <summary>Puts the text font on the element's menu, if it has one.</summary>
    public static void Apply(FrameworkElement element)
    {
        ArgumentNullException.ThrowIfNull(element);

        if (element.ContextMenu is { } menu)
        {
            menu.FontFamily = SystemFonts.MessageFontFamily;
        }
    }

    private static void OnUsesTextFontChanged(DependencyObject element, DependencyPropertyChangedEventArgs change)
    {
        if (element is not FrameworkElement owner || change.NewValue is not true)
        {
            return;
        }

        // The style can be applied before the menu is parsed, so it is given again once the element is loaded.
        Apply(owner);
        owner.Loaded += (_, _) => Apply(owner);
        owner.ContextMenuOpening += (_, _) => Apply(owner);
    }
}
