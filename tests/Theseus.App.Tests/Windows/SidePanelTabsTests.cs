using System.Windows.Controls;
using System.Windows.Data;
using Theseus.App.Controls;

namespace Theseus.Tests.Windows;

/// <summary>The side panel's tabs as the window builds them: Locks, Chains and Waiting for you, at one level.</summary>
[TestFixture]
[NonParallelizable]
public class SidePanelTabsTests
{
    [TestCase("ChainsPaneSwitch")]
    [TestCase("LocksPaneSwitch")]
    public void TheSidePanel_HasLocksChainsAndWaitingForYou_AsThreeTabsAtOneLevel(string selector) =>
        MainWindowFixture.Run((window, _) =>
        {
            SelectorGroup group = (SelectorGroup)window.FindName(selector);
            List<string> commands = MainWindowFixtureTests.Descendants<RadioButton>(group)
                .Select(tab => BindingOperations.GetBinding(tab, RadioButton.CommandProperty)!.Path.Path).ToList();

            Assert.That(commands, Is.EqualTo(new[] { "Locks.OpenCommand", "Chains.ShowChainsTabCommand", "Chains.ShowWaitingTabCommand" }));
        });

    [Test]
    public void TheChainsPanel_HasNoTabsOfItsOwn() =>
        MainWindowFixture.Run((window, _) => Assert.That(window.FindName("ChainsTabs"), Is.Null));
}
