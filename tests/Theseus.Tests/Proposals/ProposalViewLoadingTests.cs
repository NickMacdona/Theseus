using System.Windows;
using System.Windows.Controls;
using Theseus.App;
using Theseus.App.Features;
using Theseus.App.Features.Inbox;
using Theseus.App.Features.Proposals;
using Theseus.App.Views;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Features;
using Theseus.Core.Proposals;
using Theseus.Core.Refresh;
using Theseus.Tests.Features;
using Theseus.Tests.Views;

namespace Theseus.Tests.Proposals;

/// <summary>The proposal templates, loaded on the shared STA host over the real window, laid out unshown.</summary>
[TestFixture]
[NonParallelizable]
public class ProposalViewLoadingTests
{
    private const string Proposer = "errors-card";

    [Test]
    public void ProposalsResources_LoadsATemplateForEveryTypeItDraws()
    {
        WpfHost.Run(() =>
        {
            ProposalsResources dictionary = new();

            foreach (Type type in new[] { typeof(ProposalRowViewModel), typeof(ProposalDrawerItem), typeof(ProposalsSectionViewModel) })
            {
                Assert.That(dictionary[new DataTemplateKey(type)], Is.InstanceOf<DataTemplate>(), type.Name);
            }
        });
    }

    [Test]
    public async Task MainWindow_DrawsAWaitingProposalInTheInboxPanelTheBadgeAndTheDrawerSections()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard(Proposer, "Review the errors"));
        string brief = Path.Combine(fixture.Root, "brief.md");
        File.WriteAllText(brief, "# The bug");

        ProposalStore store = new(new CardDataStore(fixture.Paths.CardsRoot), fixture.Paths.CardsRoot);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        Proposal waiting = new("P0000001", Proposer, "session-1", "Fix the null total", "Fix the null total in the importer.", brief,
            ["The importer test passes.", "No new warnings."], ProposalKind.Fresh, "ABC-123", true, "The commit and what you found.", now, now,
            ProposalState.Waiting);
        Proposal approved = new("P0000002", Proposer, "session-1", "Check the exporter", "Check it.", brief, ["It exports."],
            ProposalKind.Fresh, null, false, null, now, now, ProposalState.Approved, now, null, "check-the-exporter", "Check the exporter");

        await store.UpdateAsync(Proposer, current => current with
        {
            Proposals = [waiting, approved],
            Origin = new ProposalOrigin("first-card", "First card", "P0000000", 1, ProposalKind.Fork, brief, ["Errors are reviewed daily."],
                "A weekly summary.", now),
        }, CancellationToken.None);

        (FrameworkElement root, IReadOnlyList<ResourceDictionary> resources) = WpfHost.Run(() => Open(fixture));

        try
        {
            IRefreshParticipant inbox = fixture.Registry.Contributions<IRefreshParticipant>().OfType<InboxParticipant>().Single();
            IRefreshParticipant proposals = fixture.Registry.Contributions<IRefreshParticipant>().OfType<ProposalsParticipant>().Single();
            WpfHost.Run(() => fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card(Proposer)));
            BoardSnapshot snapshot = WpfHost.Run(() => new BoardSnapshot(
                [.. fixture.Board.Cards.Select(card => card.Workstream)], [], DateTimeOffset.UtcNow));
            Action<IBoardSurface> applyInbox = await inbox.GatherAsync(snapshot, CancellationToken.None);
            Action<IBoardSurface> applyProposals = await proposals.GatherAsync(snapshot, CancellationToken.None);

            WpfHost.Run(() =>
            {
                IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
                BoardSurface surface = new(fixture.Facets, fixture.Presenter, _ => { });
                applyInbox(surface);
                applyProposals(surface);
                PanelRegistration tab = fixture.Shell.Regions.SidePanels.Panels
                    .Single(registration => registration.ViewModel is InboxPanelViewModel);
                InboxPanelViewModel panel = (InboxPanelViewModel)tab.ViewModel;
                fixture.Shell.Regions.SidePanels.Selected = tab;
                panel.Guests.Single().Rows.OfType<ProposalRowViewModel>().Single().IsExpanded = true;
                WpfHost.Layout(root);

                System.Windows.Controls.Border side = WpfHost.Descendants<System.Windows.Controls.Border>(root).Single(border => border.Name == "WidePanel");
                IReadOnlyList<string> sideText = WpfHost.VisibleText(side);
                List<string> drawerText = [.. WpfHost.VisibleText(WpfHost.Descendants<DetailDrawer>(root).Single())];
                IReadOnlyList<string> buttons = [.. WpfHost.Descendants<Button>(side)
                    .Where(button => button.Content is string).Select(button => (string)button.Content)];
                IReadOnlyList<string> choices = [.. WpfHost.Descendants<System.Windows.Controls.Primitives.ToggleButton>(side)
                    .Where(toggle => toggle.Content is string).Select(toggle => (string)toggle.Content)];

                Assert.Multiple(() =>
                {
                    Assert.That(WpfHost.VisibleText(root), Does.Contain("1 waiting on you"), "the inbox badge on the proposer's card");
                    Assert.That(sideText, Does.Contain("Inbox (1)"), "the tab counts the proposal");
                    Assert.That(sideText, Does.Contain("1 item waiting on you"));
                    Assert.That(sideText, Does.Contain("Proposed card - Review the errors"));
                    Assert.That(sideText, Does.Contain("Fix the null total"));
                    Assert.That(sideText, Does.Contain("Issue: ABC-123"));
                    Assert.That(sideText, Does.Contain("- The importer test passes.").And.Contain("- No new warnings."));
                    Assert.That(sideText, Does.Contain(brief));
                    Assert.That(sideText, Does.Contain("The commit and what you found."));
                    Assert.That(buttons, Is.SupersetOf(new[] { "Open brief", "Approve", "Reject" }));
                    Assert.That(choices, Is.SupersetOf(new[]
                    {
                        "Fork of the proposer's session", "Fresh session", "Start it now", "The proposing card waits for it (blocked-by link)",
                    }));
                    Assert.That(drawerText, Does.Contain("Proposals"));
                    Assert.That(drawerText, Does.Contain("Proposed by \"First card\" (first-card, no longer on the board) as a fork card"));
                    Assert.That(drawerText, Does.Contain("- Errors are reviewed daily."));
                    Assert.That(drawerText, Does.Contain("A weekly summary."));
                    Assert.That(drawerText, Does.Contain("\"Fix the null total\" (fresh, waiting)"));
                    Assert.That(drawerText, Does.Contain("Waiting for you in the Inbox."));
                    Assert.That(drawerText, Does.Contain("Became card \"Check the exporter\" (check-the-exporter): card removed."));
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

    private static (FrameworkElement Root, IReadOnlyList<ResourceDictionary> Resources) Open(ShellFixture fixture)
    {
        fixture.RunAll();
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
