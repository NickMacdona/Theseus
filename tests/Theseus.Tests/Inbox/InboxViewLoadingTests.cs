using System.Windows;
using System.Windows.Controls;
using Theseus.App;
using Theseus.App.Features;
using Theseus.App.Features.Inbox;
using Theseus.App.Views;
using Theseus.Core.Cards;
using Theseus.Core.Inbox;
using Theseus.Core.Refresh;
using Theseus.Tests.Features;
using Theseus.Tests.Views;

using Theseus.Core.Features;

namespace Theseus.Tests.Inbox;

/// <summary>The inbox's templates, loaded on the shared STA host over the real window, laid out unshown.</summary>
[TestFixture]
[NonParallelizable]
public class InboxViewLoadingTests
{
    [Test]
    public void InboxResources_LoadsATemplateForEveryTypeItDraws()
    {
        WpfHost.Run(() =>
        {
            InboxResources dictionary = new();

            foreach (Type type in new[]
                     {
                         typeof(InboxBadge), typeof(InboxRowViewModel), typeof(InboxPanelViewModel),
                         typeof(InboxDrawerItem), typeof(InboxDrawerSectionViewModel), typeof(WaitingOnYouViewModel),
                     })
            {
                Assert.That(dictionary[new DataTemplateKey(type)], Is.InstanceOf<DataTemplate>(), type.Name);
            }
        });
    }

    [Test]
    public async Task MainWindow_DrawsThePanelTheBadgeAndTheDrawerSectionForAnOpenQuestion()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));
        CardInbox inbox = new(new CardDataStore(fixture.Paths.CardsRoot));
        InboxAdded added = await inbox.AddAsync(new InboxRequest("card-one", "session-1", InboxItemKind.Question,
            "Which port should the stack use?\nThe second line is shown only in full.", ["8080", "9090"],
            DateTimeOffset.UtcNow), CancellationToken.None);

        (FrameworkElement root, IReadOnlyList<ResourceDictionary> resources) = WpfHost.Run(() => Open(fixture));

        try
        {
            IRefreshParticipant participant = fixture.Registry.Contributions<IRefreshParticipant>().OfType<InboxParticipant>().Single();
            WpfHost.Run(() => fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-one")));
            BoardSnapshot snapshot = WpfHost.Run(() => new BoardSnapshot(
                [.. fixture.Board.Cards.Select(card => card.Workstream)], [], DateTimeOffset.UtcNow));
            Action<IBoardSurface> apply = await participant.GatherAsync(snapshot, CancellationToken.None);

            WpfHost.Run(() =>
            {
                IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
                apply(new BoardSurface(fixture.Facets, fixture.Presenter, _ => { }));
                PanelRegistration tab = fixture.Shell.Regions.SidePanels.Panels
                    .Single(registration => registration.ViewModel is InboxPanelViewModel);
                InboxPanelViewModel panel = (InboxPanelViewModel)tab.ViewModel;
                fixture.Shell.Regions.SidePanels.Selected = tab;
                panel.Selected = panel.Items.Single();
                WpfHost.Layout(root);

                System.Windows.Controls.Border side = WpfHost.Descendants<System.Windows.Controls.Border>(root).Single(border => border.Name == "WidePanel");
                IReadOnlyList<string> sideText = WpfHost.VisibleText(side);
                List<string> drawerText = [.. WpfHost.VisibleText(WpfHost.Descendants<DetailDrawer>(root).Single())];
                IReadOnlyList<string> buttons = [.. WpfHost.Descendants<Button>(side)
                    .Where(button => button.Content is string).Select(button => (string)button.Content)];

                Assert.Multiple(() =>
                {
                    Assert.That(WpfHost.VisibleText(root), Does.Contain("1 waiting on you"), "the badge on the card");
                    Assert.That(sideText, Does.Contain("1 item waiting on you"));
                    Assert.That(sideText, Does.Contain("Inbox (1)"), "the tab says how many are open");
                    Assert.That(sideText, Does.Contain("Which port should the stack use?"));
                    Assert.That(buttons, Is.SupersetOf(new[] { "8080", "9090", "Answer", "Drop" }));
                    Assert.That(drawerText, Does.Contain("Inbox"));
                    Assert.That(drawerText, Does.Contain("Which port should the stack use?\nThe second line is shown only in full."));
                    Assert.That(drawerText, Has.Some.StartWith($"Question {added.Item.Id}"));
                    Assert.That(errors, Is.Empty);
                });
            });
        }
        finally
        {
            WpfHost.Run(() =>
            {
                foreach (ResourceDictionary dictionary in resources)
                {
                    Application.Current.Resources.MergedDictionaries.Remove(dictionary);
                }
            });
        }
    }

    [Test]
    public async Task MainWindow_DrawsTheToolbarCountWhileSomethingIsWaitingAndHidesItAtZero()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        (FrameworkElement root, IReadOnlyList<ResourceDictionary> resources) = WpfHost.Run(() => Open(fixture));

        try
        {
            WpfHost.Run(() =>
            {
                IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
                InboxPanelViewModel panel = (InboxPanelViewModel)fixture.Shell.Regions.SidePanels.Panels
                    .Single(registration => registration.ViewModel is InboxPanelViewModel).ViewModel;
                DateTimeOffset created = DateTimeOffset.UnixEpoch;
                panel.Show([new InboxItem("q1", "card-one", "session-1", InboxItemKind.Question, "Which port?", [], created,
                    InboxItemState.Open, 1, created, null, null, null)], key => key, created);
                fixture.Shell.IsSessionsPanelOpen = false;
                WpfHost.Layout(root);
                Button toolbar = WpfHost.Descendants<Button>(root).Single(button => button.DataContext is WaitingOnYouViewModel);
                IReadOnlyList<string> shown = WpfHost.VisibleText(root);
                string tip = (string)toolbar.ToolTip;

                panel.Show([], key => key, created);
                WpfHost.Layout(root);

                Assert.Multiple(() =>
                {
                    Assert.That(shown, Does.Contain("1 waiting on you"), "shown with the side area closed");
                    Assert.That(tip, Is.EqualTo("Open the Inbox in the side area"));
                    Assert.That(toolbar.Visibility, Is.EqualTo(Visibility.Collapsed), "hidden at zero");
                    Assert.That(errors, Is.Empty);
                });
            });
        }
        finally
        {
            WpfHost.Run(() =>
            {
                foreach (ResourceDictionary dictionary in resources)
                {
                    Application.Current.Resources.MergedDictionaries.Remove(dictionary);
                }
            });
        }
    }

    [Test]
    public void WindowsOwnerDesktop_DrawsAnOverlayOnAnUnshownWindowAndClearsIt()
    {
        WpfHost.Run(() =>
        {
            Window window = new();
            window.Resources["AccentFillColorDefaultBrush"] = System.Windows.Media.Brushes.SteelBlue;
            window.Resources["TextOnAccentFillColorPrimaryBrush"] = System.Windows.Media.Brushes.White;
            WindowsOwnerDesktop desktop = new();
            desktop.Attach(window);

            desktop.ShowTaskbarOverlay("9+");
            bool drawn = window.TaskbarItemInfo.Overlay is not null;
            desktop.ShowTaskbarOverlay(null);

            Assert.Multiple(() =>
            {
                Assert.That(drawn, Is.True);
                Assert.That(window.TaskbarItemInfo.Overlay, Is.Null);
                Assert.That(desktop.IsWindowActive, Is.False);
            });
        });
    }

    private static (FrameworkElement Root, IReadOnlyList<ResourceDictionary> Resources) Open(ShellFixture fixture)
    {
        fixture.Run(new InboxModule());
        IReadOnlyList<ResourceDictionary> resources = fixture.Registry.Contributions<ResourceDictionary>();

        foreach (ResourceDictionary dictionary in resources)
        {
            Application.Current.Resources.MergedDictionaries.Add(dictionary);
        }

        fixture.Shell.IsSessionsPanelOpen = true;
        fixture.Shell.Refresh();

        MainWindow window = new() { DataContext = fixture.Shell };
        FrameworkElement root = (FrameworkElement)window.Content;
        WpfHost.Layout(root);

        return (root, resources);
    }
}
