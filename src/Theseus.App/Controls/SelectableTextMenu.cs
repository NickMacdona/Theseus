using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Theseus.App.Controls.Selection;

namespace Theseus.App.Controls;

/// <summary>
/// What makes a read-only box selectable text: a right-click menu of Copy and Select all, aimed at the box that opened
/// it, and a press that selects text and goes no further, so the click, double-click or drag of a row or box the text
/// sits in does not also run. Each box is given a menu of its own, made in code: a menu set once in a shared style is a
/// single control, owned by the thread that first built the style, and a window built on another thread then cannot load.
/// </summary>
public static class SelectableTextMenu
{
    /// <summary>Gives a TextBox its own Copy and Select all menu, and keeps its presses to itself.</summary>
    public static readonly DependencyProperty IsOfferedProperty = DependencyProperty.RegisterAttached(
        "IsOffered", typeof(bool), typeof(SelectableTextMenu), new PropertyMetadata(false, OnIsOfferedChanged));

    /// <summary>Gets <see cref="IsOfferedProperty"/>.</summary>
    public static bool GetIsOffered(DependencyObject element) => (bool)element.GetValue(IsOfferedProperty);

    /// <summary>Sets <see cref="IsOfferedProperty"/>.</summary>
    public static void SetIsOffered(DependencyObject element, bool value) => element.SetValue(IsOfferedProperty, value);

    private static ContextMenu For(TextBox box) => new()
    {
        Items =
        {
            new MenuItem { Header = "_Copy", Command = ApplicationCommands.Copy, CommandTarget = box, InputGestureText = "Ctrl+C" },
            new MenuItem { Header = "Select _all", Command = ApplicationCommands.SelectAll, CommandTarget = box, InputGestureText = "Ctrl+A" },
        },
    };

    // In a pane, Copy and Select all are the pane's, since a press there selects across the pane, not inside one box.
    private static void OnMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is TextBox { ContextMenu: { } menu } box)
        {
            IInputElement target = DocumentSelection.PaneAround(box) ?? box;

            foreach (MenuItem item in menu.Items.OfType<MenuItem>())
            {
                item.CommandTarget = target;
            }
        }
    }

    private static void OnIsOfferedChanged(DependencyObject element, DependencyPropertyChangedEventArgs change)
    {
        if (element is not TextBox box)
        {
            return;
        }

        box.ContextMenu = change.NewValue is true ? For(box) : null;
        box.RemoveHandler(UIElement.MouseDownEvent, (MouseButtonEventHandler)OnPress);
        box.ContextMenuOpening -= OnMenuOpening;

        if (change.NewValue is true)
        {
            box.AddHandler(UIElement.MouseDownEvent, (MouseButtonEventHandler)OnPress, handledEventsToo: true);
            box.ContextMenuOpening += OnMenuOpening;
        }
    }

    // Runs after the box has begun its selection, so marking the press handled stops only its ancestors' bindings.
    private static void OnPress(object sender, MouseButtonEventArgs e) => e.Handled = true;
}
