using System.Windows;
using System.Windows.Controls;
using Theseus.App;
using Theseus.App.Features;
using Theseus.App.Features.Lineage;
using Theseus.App.Views;
using Theseus.Core.Cards;
using Theseus.Core.Lineage;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;
using Theseus.Tests.Features;
using Theseus.Tests.Views;

namespace Theseus.Tests.Lineage;

/// <summary>The lineage templates, loaded on the shared STA host over the real window, laid out unshown.</summary>
[TestFixture]
[NonParallelizable]
public class LineageViewLoadingTests
{
    [Test]
    public void LineageResources_LoadsATemplateForEveryTypeItDraws()
    {
        WpfHost.Run(() =>
        {
            LineageResources dictionary = new();

            foreach (Type type in new[]
                     {
                         typeof(LineageBadge), typeof(LineageNodeRow), typeof(LineagePanelViewModel), typeof(RelationRow),
                         typeof(CheckpointRow), typeof(SplitRowViewModel), typeof(LineageSectionViewModel),
                     })
            {
                Assert.That(dictionary[new DataTemplateKey(type)], Is.InstanceOf<DataTemplate>(), type.Name);
            }
        });
    }

    [Test]
    public async Task MainWindow_DrawsTheBadgesTheTreeAndTheDrawerSectionForASplitCard()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("parent-card", "Parent card").WithCard("fork-a", "Fork A"));
        LineageStore store = new(new CardDataStore(fixture.Paths.CardsRoot), fixture.Paths.CardsRoot);
        DateTimeOffset forked = new(2030, 1, 2, 8, 0, 0, TimeSpan.Zero);

        await store.UpdateAsync("parent-card", lineage => lineage with
        {
            Title = "Parent card",
            Children = [new ForkChild("fork-a", "Fork A", forked), new ForkChild("fork-deleted", "Deleted fork", forked)],
            Checkpoints = [new Checkpoint("cp-1", "Design settled", CheckpointKind.Compaction, forked.AddMinutes(-5), "s", null, null, 6, 9_000)
            {
                PreTokens = 150_000,
                PostTokens = 9_000,
                SummaryPath = store.SummaryPathFor("parent-card", "cp-1"),
            }],
        }, CancellationToken.None);
        await store.UpdateAsync("fork-a", lineage => lineage with
        {
            Title = "Fork A",
            Origin = new ForkOrigin("parent-card", "Parent card", "s", "cp-1", "Design settled", forked, 8, 2, "You own the importer.", "Fork A")
            {
                State = ForkState.Started,
            },
        }, CancellationToken.None);

        (FrameworkElement root, IReadOnlyList<ResourceDictionary> resources) = WpfHost.Run(() => Open(fixture));

        try
        {
            IRefreshParticipant participant = fixture.Registry.Contributions<IRefreshParticipant>().OfType<LineageParticipant>().Single();
            WpfHost.Run(() => fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("parent-card")));
            BoardSnapshot snapshot = WpfHost.Run(() => new BoardSnapshot(
                [.. fixture.Board.Cards.Select(card => card.Workstream)], [], DateTimeOffset.UtcNow));
            Action<IBoardSurface> apply = await participant.GatherAsync(snapshot, CancellationToken.None);

            WpfHost.Run(() =>
            {
                IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
                apply(new BoardSurface(fixture.Facets, fixture.Presenter, _ => { }));
                fixture.Shell.Regions.SidePanels.Selected = fixture.Shell.Regions.SidePanels.Panels
                    .Single(registration => registration.Title == "Lineage");
                WpfHost.Layout(root);

                IReadOnlyList<string> sideText = WpfHost.VisibleText(WpfHost.Descendants<SidePanel>(root).Single());
                DetailDrawer drawer = WpfHost.Descendants<DetailDrawer>(root).Single();
                List<string> drawerText = [.. WpfHost.VisibleText(drawer)];
                IReadOnlyList<string> buttons = [.. WpfHost.Descendants<Button>(drawer)
                    .Where(button => button.Content is string).Select(button => (string)button.Content)];

                Assert.Multiple(() =>
                {
                    Assert.That(WpfHost.VisibleText(root), Does.Contain("fork of Parent card"), "the badge on the fork");
                    Assert.That(WpfHost.VisibleText(root), Does.Contain("2 forks"), "the badge on the parent");
                    Assert.That(sideText, Does.Contain("1 card split into 2 forks."));
                    Assert.That(sideText, Is.SupersetOf(new[] { "Parent card", "Fork A", "Deleted fork", "gone" }));
                    Assert.That(sideText, Does.Contain("forked 2 turns after checkpoint \"Design settled\""));
                    Assert.That(sideText, Does.Contain(LineagePanelViewModel.Rule));
                    Assert.That(drawerText, Is.SupersetOf(new[] { "Lineage", "Forks", "Checkpoints", "Design settled" }));
                    Assert.That(drawerText, Does.Contain("2030-01-02 07:55 UTC, compaction, 6 turns, 150k to 9k tokens"));
                    Assert.That(buttons, Is.SupersetOf(new[] { "Record checkpoint", "Ask for a tidy", "Split...", "Tell forks" }));
                    Assert.That(errors, Is.Empty);
                });
            });
        }
        finally
        {
            Close(resources);
        }
    }

    [Test]
    public async Task SplitForm_DrawsARowPerChildTheFactsAndWhatBecameOfEachFork()
    {
        using LineageBed bed = new();
        bed.Book.SetCards([LineageBed.Card(LineageBed.ParentKey, "Parent card", LineageBed.ParentSession)]);

        SplitService split = new(new LineageBoardTests.QuietHost(), bed.Store, bed.Book, new SessionsSeen(Path.Combine(bed.Root, "sessions-seen")),
            _ => true, () => bed.Now, TimeSpan.FromSeconds(5));
        LineageSectionViewModel section = new(bed.Service, split, bed.Book, new LineageBoardTests.NoRefresh(), () => [], _ => { });
        LineageResources resources = WpfHost.Run(() =>
        {
            LineageResources dictionary = new();
            Application.Current.Resources.MergedDictionaries.Add(dictionary);

            return dictionary;
        });

        try
        {
            WpfHost.Run(() => section.ShowCard(LineageBed.ParentKey));
            await WpfHost.Run(section.OpenSplitAsync);

            (IReadOnlyList<string> formText, IReadOnlyList<string> formButtons, IReadOnlyList<string> formErrors) = WpfHost.Run(() => Draw(section));

            WpfHost.Run(() =>
            {
                section.SplitRows[0].Title = "Importer fork";
                section.SplitRows[0].Role = "You own the importer.";
                section.SplitRows.RemoveAt(1);
            });
            await WpfHost.Run(section.StartSplitAsync);
            WpfHost.Run(WpfHost.Pump);

            (IReadOnlyList<string> afterText, _, IReadOnlyList<string> afterErrors) = WpfHost.Run(() => Draw(section));

            Assert.Multiple(() =>
            {
                Assert.That(formText, Is.SupersetOf(new[] { "Split into", SplitService.NoLiveSessionNote, "Title", "Role (sent to the fork as you type it)" }));
                Assert.That(formButtons, Is.SupersetOf(new[] { "Add a child", "Start", "Cancel", "Remove" }));
                Assert.That(formButtons.Count(button => button == "Remove"), Is.EqualTo(2), "the form opens with two children");
                Assert.That(afterText, Has.Some.StartWith("Importer fork: failed. "));
                Assert.That(afterText, Has.None.EqualTo("Split into"), "the form closes once the split has run");
                Assert.That(formErrors.Concat(afterErrors), Is.Empty);
            });
        }
        finally
        {
            Close([resources]);
        }
    }

    private static (IReadOnlyList<string> Text, IReadOnlyList<string> Buttons, IReadOnlyList<string> Errors) Draw(LineageSectionViewModel section)
    {
        List<string> errors = [];
        IReadOnlyList<string> watched = WpfHost.WatchBindingErrors();
        ContentControl host = new() { Content = section };

        WpfHost.Layout(host, 420, 900);
        errors.AddRange(watched);

        return ([.. WpfHost.VisibleText(host)],
            [.. WpfHost.Descendants<Button>(host).Where(button => button.Content is string && Shown(button))
                .Select(button => (string)button.Content)],
            errors);
    }

    private static bool Shown(DependencyObject element)
    {
        for (DependencyObject? current = element; current is not null; current = System.Windows.Media.VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static void Close(IReadOnlyList<ResourceDictionary> resources) =>
        WpfHost.Run(() =>
        {
            foreach (ResourceDictionary dictionary in resources)
            {
                Application.Current.Resources.MergedDictionaries.Remove(dictionary);
            }
        });

    private static (FrameworkElement Root, IReadOnlyList<ResourceDictionary> Resources) Open(ShellFixture fixture)
    {
        fixture.Run(new LineageModule());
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
