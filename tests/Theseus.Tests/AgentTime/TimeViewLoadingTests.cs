using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Theseus.App;
using Theseus.App.Features;
using Theseus.App.Features.Time;
using Theseus.App.Views;
using Theseus.Core.Domain;
using Theseus.Core.Features;
using Theseus.Core.Refresh;
using Theseus.Tests.Features;
using Theseus.Tests.Views;

namespace Theseus.Tests.AgentTime;

/// <summary>The Time feature's templates, loaded on the shared STA host over the real window, laid out unshown.</summary>
[TestFixture]
[NonParallelizable]
public class TimeViewLoadingTests
{
    private const string SessionId = "3c3c3c3c-1111-4222-8333-444455556666";
    private const string Builder = "a1a1a1a1a1a1a1a1a";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    [Test]
    public void TimeResources_LoadsATemplateForEveryTypeItDraws()
    {
        WpfHost.Run(() =>
        {
            TimeResources dictionary = new();

            foreach (Type type in new[]
                     {
                         typeof(TimeBadge), typeof(TimeSourceRow), typeof(TimeTicketRow), typeof(TimeSectionViewModel),
                         typeof(TimeDayRow), typeof(TimeExportRow), typeof(TimePanelViewModel), typeof(TimeSilenceRow),
                     })
            {
                Assert.That(dictionary[new DataTemplateKey(type)], Is.InstanceOf<DataTemplate>(), type.Name);
            }
        });
    }

    [Test]
    public async Task Module_RefusesToStartOnASettingsFileWithAnInvalidPatternAndNamesIt()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        string settings = Path.Combine(fixture.Paths.FeaturesDirectory, "time.json");
        Directory.CreateDirectory(fixture.Paths.FeaturesDirectory);
        File.WriteAllText(settings, """{"buildTestPatterns":["\\bmake\\b","dotnet (build"]}""");

        FeatureSettingsException thrown = Assert.Throws<FeatureSettingsException>(
            () => WpfHost.Run(() => fixture.Run(new TimeModule())))!;

        Assert.That(thrown.Message, Does.Contain("'dotnet (build'").And.Contain(settings));
    }

    [Test]
    public async Task Module_ReadsToolNamesAndLimitsFromItsSettingsFile()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        Directory.CreateDirectory(fixture.Paths.FeaturesDirectory);
        File.WriteAllText(Path.Combine(fixture.Paths.FeaturesDirectory, "time.json"),
            """{"writeTools":["Patch"],"shellTools":["Run"],"buildTestPatterns":["^verify"],"silenceLimitMinutes":30,"subAgentQuietMinutes":5}""");

        Assert.That(() => WpfHost.Run(() => fixture.Run(new TimeModule())), Throws.Nothing);
    }

    [Test]
    public async Task MainWindow_DrawsTheBadgeTheDrawerSectionAndThePanelForAMeasuredCard()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));
        WriteTranscripts(fixture);

        (FrameworkElement root, IReadOnlyList<ResourceDictionary> resources) = WpfHost.Run(() => Open(fixture));

        try
        {
            TimeParticipant participant = fixture.Registry.Contributions<IRefreshParticipant>().OfType<TimeParticipant>().Single();
            TimeSectionViewModel section = (TimeSectionViewModel)fixture.Registry.Contributions<DrawerSectionRegistration>()
                .Single(registration => registration.Title == "Time").ViewModel;
            IReadOnlyList<string> errors = WpfHost.Run(WpfHost.WatchBindingErrors);

            WpfHost.Run(() => fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-one")));

            await WpfHost.Run(() =>
            {
                section.EstimateText = "1";

                return section.SaveEstimateAsync();
            });

            IReadOnlyList<string> all = await RefreshUntilAsync(fixture, participant, root, text => text.Any(line => line.EndsWith("40m / 1h", StringComparison.Ordinal)));

            await WpfHost.Run(() => ((TimePanelViewModel)Panel(fixture).ViewModel).ExportAsync());

            WpfHost.Run(() =>
            {
                fixture.Shell.Regions.SidePanels.Selected = Panel(fixture);
                WpfHost.Layout(root);

                SidePanel side = WpfHost.Descendants<SidePanel>(root).Single();
                IReadOnlyList<string> sideText = WpfHost.VisibleText(side);
                IReadOnlyList<string> drawerText = WpfHost.VisibleText(WpfHost.Descendants<DetailDrawer>(root).Single());
                IReadOnlyList<string> sideButtons = [.. WpfHost.Descendants<Button>(side)
                    .Where(button => button.Content is string && button.Visibility == Visibility.Visible)
                    .Select(button => (string)button.Content)];
                IReadOnlyList<string> drawerButtons = [.. WpfHost.Descendants<Button>(WpfHost.Descendants<DetailDrawer>(root).Single())
                    .Where(button => button.Content is string).Select(button => (string)button.Content)];

                Assert.Multiple(() =>
                {
                    Assert.That(all, Has.Some.EndsWith("40m / 1h"), "the badge on the card");
                    Assert.That(drawerText, Does.Contain("Time"));
                    Assert.That(drawerText, Has.Some.Matches<string>(line => line.StartsWith("Agent time: ") && line.EndsWith("40m in total")));
                    Assert.That(drawerText, Has.Some.StartsWith("Attended time: "));
                    Assert.That(drawerText, Does.Contain("Estimate 1h: 20m left."));
                    Assert.That(drawerText, Does.Contain("Time goes to KEY-1 (the card's first issue key)."));
                    Assert.That(drawerText, Does.Contain("Session 3c3c3c3c"));
                    Assert.That(drawerText, Does.Contain($"Sub-agent general-purpose: Agent {Builder}"));
                    Assert.That(drawerButtons, Is.SupersetOf(new[] { "Save estimate", "Set ticket", "Follow the card" }));
                    Assert.That(sideText, Does.Contain("Past exports"));
                    Assert.That(sideText, Does.Contain("1 session(s), 1 sub-agent(s) counted, 0 not counted"));
                    Assert.That(sideText, Does.Contain("Agent 40m, attended 0s, over 1 ticket-day(s)."));
                    Assert.That(sideText, Has.Some.StartsWith("Exported 1 entry, 40m of agent time, to "));
                    Assert.That(sideText, Does.Contain("Not posted."));
                    Assert.That(sideText, Does.Contain(
                        "Posting is not configured: no pack is loaded. A pack offers it by declaring an action named time.post."));
                    Assert.That(sideButtons, Does.Contain("Export"));
                    Assert.That(sideButtons, Does.Not.Contain("Post"), "no Post without a pack action");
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

    private static PanelRegistration Panel(ShellFixture fixture) =>
        fixture.Shell.Regions.SidePanels.Panels.Single(registration => registration.Title == "Time");

    /// <summary>Thirty minutes of session and a builder for ten of them, an hour before the fixture's clock.</summary>
    private static void WriteTranscripts(ShellFixture fixture)
    {
        string project = Path.Combine(fixture.Paths.ProjectsDirectory, "C--work-sample-repo");
        string agents = Path.Combine(project, SessionId, "subagents");
        Directory.CreateDirectory(agents);

        DateTimeOffset start = new(2030, 1, 2, 8, 0, 0, TimeSpan.Zero);
        double offset = (start - TimeLines.Start).TotalMinutes;

        File.WriteAllText(Path.Combine(project, SessionId + ".jsonl"), string.Concat(new[]
        {
            TimeLines.Prompt(offset), TimeLines.Assistant(offset + 1), TimeLines.TurnDuration(offset + 30, 30),
        }.Select(line => line + "\n")));
        File.WriteAllText(Path.Combine(agents, $"agent-{Builder}.jsonl"), string.Concat(new[]
        {
            TimeLines.Prompt(offset + 5), TimeLines.Assistant(offset + 6, ("Write", "<root>/a.cs", null)), TimeLines.ToolResult(offset + 15),
        }.Select(line => TimeLines.ForAgent(line, Builder) + "\n")));
        File.WriteAllText(Path.Combine(agents, $"agent-{Builder}.meta.json"),
            $$"""{"agentType":"general-purpose","description":"Agent {{Builder}}","toolUseId":"tool-task-1","finished":true}""");
    }

    /// <summary>
    /// Refreshes as the board does until the card's first measuring has completed in the background
    /// and the text asked for is drawn.
    /// </summary>
    private static async Task<IReadOnlyList<string>> RefreshUntilAsync(
        ShellFixture fixture, TimeParticipant participant, FrameworkElement root, Func<IReadOnlyList<string>, bool> ready)
    {
        Stopwatch clock = Stopwatch.StartNew();

        while (true)
        {
            BoardSnapshot snapshot = WpfHost.Run(() => new BoardSnapshot(
                [.. fixture.Board.Cards.Select(card => card.Workstream with { LastSessionId = SessionId, JiraKeys = ["KEY-1"] })],
                [], DateTimeOffset.UtcNow));
            Action<IBoardSurface> apply = await participant.GatherAsync(snapshot, CancellationToken.None);

            IReadOnlyList<string> text = WpfHost.Run(() =>
            {
                apply(new BoardSurface(fixture.Facets, fixture.Presenter, _ => { }));
                WpfHost.Layout(root);

                return WpfHost.VisibleText(root);
            });

            if (ready(text) || clock.Elapsed > Patience)
            {
                return text;
            }

            await Task.Delay(50);
        }
    }

    private static (FrameworkElement Root, IReadOnlyList<ResourceDictionary> Resources) Open(ShellFixture fixture)
    {
        fixture.Run(new TimeModule());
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
