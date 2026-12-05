using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Theseus.App.Platform;
using Theseus.ViewModels.Primitives;

namespace Theseus.Tests.Windows;

/// <summary>Every press in the window has its time written, named as a screen reader names it, and a slow one is a warning.</summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class CommandTimingLogTests
{
    private readonly List<string> _information = [];
    private readonly List<string> _warnings = [];

    [SetUp]
    public void SetUp()
    {
        _information.Clear();
        _warnings.Clear();
    }

    [Test]
    public void APress_IsWritten_UnderTheNameAScreenReaderGives()
    {
        Button button = Pressable("Start", new Command(_ => { }));

        Press(button);

        Assert.Multiple(() =>
        {
            Assert.That(_information, Is.EqualTo(new[] { "Start" }));
            Assert.That(_warnings, Is.Empty);
        });
    }

    [Test]
    public void APressThatHoldsTheThreadOverAQuarterOfASecond_IsAWarning()
    {
        Button button = Pressable("Refresh", new Command(_ => Thread.Sleep(300)));

        Press(button);

        Assert.Multiple(() =>
        {
            Assert.That(_warnings, Is.EqualTo(new[] { "Refresh" }));
            Assert.That(_information, Is.Empty);
        });
    }

    [Test]
    public void AMenuItemsPress_IsNamedByItsHeader_WithoutItsAccessKey()
    {
        StackPanel root = new();
        MenuItem item = new() { Header = "_Resume after failing runs" };
        root.Children.Add(new Menu { Items = { item } });
        Watch(root);

        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
        DialogHost.Pump();

        Assert.That(_information, Is.EqualTo(new[] { "Resume after failing runs" }));
    }

    private static void Press(Button button)
    {
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
        DialogHost.Pump();
    }

    private Button Pressable(string name, Command command)
    {
        StackPanel root = new();
        Button button = new() { Command = command };
        AutomationProperties.SetName(button, name);
        root.Children.Add(button);
        Watch(root);

        return button;
    }

    private void Watch(UIElement root) =>
        new CommandTimingLog((_, values) => _information.Add((string)values[0]!), (_, values) => _warnings.Add((string)values[0]!)).Watch(root);
}
