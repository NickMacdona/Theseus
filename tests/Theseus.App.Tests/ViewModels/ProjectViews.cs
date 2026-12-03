using Grouping = Theseus.Model.Settings.ProjectViewGrouping;
using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ProjectViewFixtures;
using Theseus.Infrastructure.Persistence.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// Project views over the accepted mockup's two projects (1.1d PR 1's fixtures), with what their buttons ran recorded,
/// for the view model, layout and markup tests of PR 2.
/// </summary>
internal sealed class ProjectViews
{
    private readonly TestProjectsFolder _folder;

    public ProjectViews(TestProjectsFolder folder) => _folder = folder;

    /// <summary>Where folds and the pane's width are kept; a view built again over it is Theseus restarted.</summary>
    public MemorySettingsStore Settings { get; } = Flow();

    // The 1.1d and 1.1f view tests read the rounds-and-work lens; the objectives lens is the default,
    // which ObjectivesLensTests checks on a store of its own.
    private static MemorySettingsStore Flow()
    {
        MemorySettingsStore store = new MemorySettingsStore();
        store.Write(store.Read() with
        {
            ProjectGrouping = new Dictionary<string, Grouping>(StringComparer.OrdinalIgnoreCase)
            {
                [TheseusProject] = Grouping.Flow,
                [ProjectViewFixtures.BuildYourMarket] = Grouping.Flow,
                [OneProject] = Grouping.Flow,
                ["bym"] = Grouping.Flow,
                ["theseus-clarity"] = Grouping.Flow,
            },
        });

        return store;
    }

    /// <summary>What the buttons ran, in order, such as "AcceptSpec:project-view" or "Focus:git-22".</summary>
    public List<string> Ran { get; } = [];

    /// <summary>The criteria ticked and objectives edited and added, in order, such as "Tick:12:True", "Edit:1.1" or "Add:1".</summary>
    public List<string> Edited { get; } = [];

    /// <summary>What the view said in the status bar, in order.</summary>
    public List<string> Notices { get; } = [];

    public ProjectCommands Actions => new(
        spec => Ran.Add($"OpenSpec:{spec.Slug}"),
        spec => Ran.Add($"AcceptSpec:{spec.Slug}"),
        key => Ran.Add($"Verify:{key}"),
        key => Ran.Add($"Focus:{key}"),
        key => Ran.Add($"Start:{key}"),
        key => Ran.Add($"Stop:{key}"),
        path => Ran.Add($"Open:{path}"),
        Notices.Add,
        (project, key) => Ran.Add($"AddToProject:{project}:{key}"))
    {
        ReviewProposal = id => Ran.Add($"ReviewProposal:{id}"),
        AnswerStartRequest = (id, allow) => Ran.Add($"AnswerStartRequest:{id}:{allow}"),
        AnswerQuestion = (key, answer) => Ran.Add($"AnswerQuestion:{key}:{answer ?? "(own words)"}"),
        LeavePaused = (key, at) => Ran.Add($"LeavePaused:{key}:{at:O}"),
        StartProject = () => Ran.Add("StartProject"),
        ResetBreaker = key => Ran.Add($"ResetBreaker:{key}"),
        ResetBreakerAndStart = key => Ran.Add($"ResetBreakerAndStart:{key}"),
        OpenOptions = () => Ran.Add("OpenOptions"),
        ClearVerifiers = project => Ran.Add($"ClearVerifiers:{project}"),
        OpenLinks = key => Ran.Add($"OpenLinks:{key}"),
        StartVerifier = key => Ran.Add($"StartVerifier:{key}"),
        KeepInProject = (key, project) => Ran.Add($"KeepInProject:{key}:{project}"),
    };

    public ProjectViewEdits Edits => new((_, criterion, ticked) => Edited.Add($"Tick:{criterion.Line}:{ticked}"),
        objective => Edited.Add($"Edit:{objective.Number}"),
        phase => Edited.Add($"Add:{phase}"))
    {
        EditFile = (edit, done) =>
        {
            string path = Path.Combine(_folder.Home(ScaleFixtures.Large), "project.md");
            File.WriteAllText(path, edit(File.ReadAllText(path)));
            Notices.Add(done);
        },
        AskText = (title, _, _) =>
        {
            Asked.Add(title);

            return Answers.Count > 0 ? Answers.Dequeue() : null;
        },
    };

    /// <summary>What the next questions the view asks are answered with, in order; none left answers as if cancelled.</summary>
    public Queue<string?> Answers { get; } = [];

    /// <summary>The titles of the questions the view asked, in order.</summary>
    public List<string> Asked { get; } = [];

    /// <summary>What the view told cards, as "key: text".</summary>
    public List<string> Told { get; } = [];

    /// <summary>
    /// The large project of <see cref="ScaleFixtures"/>, its overview read with the owner's names as the shell reads them,
    /// and its lead card, <paramref name="lead"/>, on the board when given.
    /// </summary>
    public ProjectViewModel Large(string? lead = "large-lead", ProjectViewModel? previous = null, bool write = true)
    {
        ProjectFileReading reading = write ? ScaleFixtures.WriteLarge(_folder) : Read(_folder, ScaleFixtures.Large);
        ProjectOverview overview = ProjectOverview.For(reading.File!, [], [], [], 0, ownerNames: ScaleFixtures.Names);

        return ProjectViewModel.Build(reading, [], LinksOn([], []), Tabs(ScaleFixtures.Large), Settings,
            Actions with { TellCard = (key, text) => Told.Add($"{key}: {text}") }, null, Edits, previous, overview, lead);
    }

    /// <summary>Theseus bootstrap, with git-22 in this state, open in its tab beside BuildYourMarket's.</summary>
    public ProjectViewModel Theseus(SessionLifecycle git22 = SessionLifecycle.Idle, ProjectViewModel? previous = null,
        bool canStart = true, ProjectCommands? actions = null, Func<string, System.Windows.Input.ICommand?>? tabCommands = null)
    {
        ProjectFileReading reading = WriteTheseus(_folder);
        IReadOnlyList<PieceCard> cards = [Card(Git22, git22) with { CanStart = canStart }];
        IReadOnlyList<PieceOfWork> pieces = PiecesOfWork.Build(reading, _ => null, cards, []);

        return ProjectViewModel.Build(reading, pieces, LinksOn([], cards), Tabs(TheseusProject, tabCommands), Settings, actions ?? Actions, null,
            Edits, previous);
    }

    /// <summary>BuildYourMarket MCP with its fifteen links and no session, unless cards or links are given.</summary>
    public ProjectViewModel BuildYourMarket(ProjectViewModel? previous = null, ProjectCommands? actions = null,
        IReadOnlyList<PieceCard>? cards = null, IReadOnlyList<Link>? links = null, string? clearUpNotice = null,
        Func<IReadOnlyList<PieceOfWork>, IReadOnlyList<WaitItem>>? otherWaits = null, IReadOnlyList<string>? underway = null)
    {
        links ??= BuildYourMarketLinks();
        cards ??= BuildYourMarketBoard();
        IReadOnlyList<PieceOfWork> pieces = BuildYourMarketPieces(_folder, cards, links);
        ProjectFileReading reading = Read(_folder, ProjectViewFixtures.BuildYourMarket);
        ProjectOverview? overview = clearUpNotice is null && otherWaits is null && underway is null
            ? null
            : ProjectOverview.For(reading.File!, pieces, links, [], 0, clearUpNotice: clearUpNotice, underway: underway,
                otherWaits: otherWaits?.Invoke(pieces));

        return ProjectViewModel.Build(reading, pieces, LinksOn(links, cards), Tabs(ProjectViewFixtures.BuildYourMarket), Settings,
            actions ?? Actions, null, Edits, previous, overview);
    }

    /// <summary>The one-piece project of <see cref="ProjectViewFixtures.WriteOne"/>, its card in this state.</summary>
    public ProjectViewModel One(string pipeline, IReadOnlyDictionary<string, string>? records = null,
        SessionLifecycle lifecycle = SessionLifecycle.NotStarted, ProjectViewModel? previous = null, ProjectCommands? actions = null)
    {
        ProjectFileReading reading = WriteOne(_folder, pipeline, records);
        IReadOnlyList<PieceCard> cards = [Card(ACard, lifecycle)];
        IReadOnlyList<PieceOfWork> pieces = PiecesOfWork.Build(reading, _ => null, cards, []);

        return ProjectViewModel.Build(reading, pieces, LinksOn([], cards), Tabs(OneProject), Settings, actions ?? Actions, null, Edits, previous);
    }

    /// <summary>A view of any readable project, its pieces built against these cards and links.</summary>
    public ProjectViewModel Of(ProjectFileReading reading, IReadOnlyList<PieceCard> cards, IReadOnlyList<Link>? links = null,
        ProjectViewModel? previous = null)
    {
        IReadOnlyList<PieceOfWork> pieces = PiecesOfWork.Build(reading, _ => null, cards, links ?? []);

        return ProjectViewModel.Build(reading, pieces, LinksOn(links ?? [], cards), Tabs(reading.Name), Settings, Actions, null,
            Edits, previous);
    }

    /// <summary>The one-piece project with these proposals waiting, the overview worked out as the board does.</summary>
    public ProjectViewModel OneWith(IReadOnlyList<Theseus.Model.Proposals.WorkstreamProposal> proposals,
        IReadOnlyList<StartRequest>? startRequests = null)
    {
        ProjectFileReading reading = WriteOne(_folder, "feature", null);
        IReadOnlyList<PieceCard> cards = [Card(ACard, SessionLifecycle.Idle)];
        IReadOnlyList<PieceOfWork> pieces = PiecesOfWork.Build(reading, _ => null, cards, []);
        ProjectOverview overview = ProjectOverview.For(reading.File!, pieces, [], proposals, 0, startRequests, key => $"title of {key}");

        return ProjectViewModel.Build(reading, pieces, LinksOn([], cards), Tabs(OneProject), Settings, Actions, null, Edits, null,
            overview);
    }

    /// <summary>One's view, its card named by a second project, alpha, too: read as the shell reads it, through the projects.</summary>
    public ProjectViewModel OneAlsoInAlpha(ProjectCommands? actions = null, ProjectViewModel? previous = null)
    {
        WriteOne(_folder, "feature", null);
        _folder.Write("alpha/project.md", TestProjectsFolder.ProjectText("Alpha", body: "## Phase 0: Start\n\n### Objective 0.1: X\n"
            + "- [ ] A.\n\n**Pipeline:** feature\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n"
            + $"| {ACard} | alpha-piece | owner/x | a-repo |\n"));
        IReadOnlyList<ProjectFileReading> readings = new ProjectFileRepository().ReadAll(_folder.Folder);
        IReadOnlyList<PieceCard> cards = [Card(ACard, SessionLifecycle.Idle)];
        Project one = new ProjectSet(readings, ProjectMembers.From(readings), new ProjectBoardFacts([], [], cards, [], StageReports.None))
            .Named(OneProject)!;
        ProjectOverview overview = one.Overview(new ProjectOverviewFacts([], [], key => $"title of {key}"));

        return ProjectViewModel.Build(one.Reading, one.Pieces, LinksOn([], cards), Tabs(OneProject), Settings, actions ?? Actions, null, Edits,
            previous, overview);
    }

    /// <summary>One tab per project in the folder that reads, this one open.</summary>
    public IReadOnlyList<ProjectTabViewModel> Tabs(string open, Func<string, System.Windows.Input.ICommand?>? commands = null) =>
        ProjectTabViewModel.For(new ProjectFileRepository().ReadAll(_folder.Folder), open, commands ?? (_ => null));
}
