using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Theseus.App.Behaviors;
using Theseus.ViewModels.Primitives;

namespace Theseus.Tests.Selection;

/// <summary>A heading's click runs on release, as a button's does, so the press that starts a drag runs nothing.</summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ClickOnReleaseTests
{
    private static MouseButtonEventArgs Mouse(RoutedEvent routed) =>
        new(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = routed };

    private static (Border Heading, Func<int> Runs) Heading()
    {
        int runs = 0;
        Border heading = new();
        ClickOnRelease.SetCommand(heading, new Command(_ => runs++));

        return (heading, () => runs);
    }

    [Test]
    public void APressAndARelease_RunTheCommandOnce()
    {
        (Border heading, Func<int> runs) = Heading();

        heading.RaiseEvent(Mouse(UIElement.MouseLeftButtonDownEvent));
        heading.RaiseEvent(Mouse(UIElement.MouseLeftButtonUpEvent));

        Assert.That(runs(), Is.EqualTo(1));
    }

    [Test]
    public void APressAlone_RunsNothing()
    {
        (Border heading, Func<int> runs) = Heading();

        heading.RaiseEvent(Mouse(UIElement.MouseLeftButtonDownEvent));

        Assert.That(runs(), Is.Zero);
    }

    [Test]
    public void AReleaseWithoutAPressOnIt_RunsNothing()
    {
        (Border heading, Func<int> runs) = Heading();

        heading.RaiseEvent(Mouse(UIElement.MouseLeftButtonUpEvent));

        Assert.That(runs(), Is.Zero);
    }

    [Test]
    public void APressThatSomethingElseTookFirst_RunsNothingOnRelease()
    {
        (Border heading, Func<int> runs) = Heading();
        MouseButtonEventArgs press = Mouse(UIElement.MouseLeftButtonDownEvent);
        press.Handled = true;

        heading.RaiseEvent(press);
        heading.RaiseEvent(Mouse(UIElement.MouseLeftButtonUpEvent));

        Assert.That(runs(), Is.Zero);
    }
}
