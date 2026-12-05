using System.Windows;
using System.Windows.Input;

namespace Theseus.App.Behaviors;

/// <summary>
/// Runs a command when the left button is pressed and released on the element, as a button does, rather than on the press
/// as a mouse binding does, so a drag that starts on it to select text runs nothing.
/// </summary>
public static class ClickOnRelease
{
    /// <summary>The command a click runs.</summary>
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(ClickOnRelease), new PropertyMetadata(null, OnCommandChanged));

    private static readonly DependencyProperty IsPressedProperty = DependencyProperty.RegisterAttached(
        "IsPressed", typeof(bool), typeof(ClickOnRelease), new PropertyMetadata(false));

    /// <summary>Gets <see cref="CommandProperty"/>.</summary>
    public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);

    /// <summary>Sets <see cref="CommandProperty"/>.</summary>
    public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

    private static void OnCommandChanged(DependencyObject element, DependencyPropertyChangedEventArgs change)
    {
        if (element is not UIElement target)
        {
            return;
        }

        target.MouseLeftButtonDown -= OnPress;
        target.MouseLeftButtonUp -= OnRelease;

        if (change.NewValue is not null)
        {
            target.MouseLeftButtonDown += OnPress;
            target.MouseLeftButtonUp += OnRelease;
        }
    }

    private static void OnPress(object sender, MouseButtonEventArgs e)
    {
        if (!e.Handled)
        {
            ((UIElement)sender).SetValue(IsPressedProperty, true);
        }
    }

    private static void OnRelease(object sender, MouseButtonEventArgs e)
    {
        UIElement target = (UIElement)sender;
        bool pressed = (bool)target.GetValue(IsPressedProperty);
        target.SetValue(IsPressedProperty, false);

        if (!pressed || e.Handled || GetCommand(target) is not { } command || !command.CanExecute(null))
        {
            return;
        }

        e.Handled = true;
        command.Execute(null);
    }
}
