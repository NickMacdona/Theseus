using System.IO;
using Theseus.Model.Abstractions;
using Theseus.Model.Links;
using Theseus.Model.Persistence;
using Theseus.Model.Projects;
using Theseus.Model.Questions;
using Theseus.Model.Sessions;
using Theseus.Model.Stopping;
using Theseus.Model.Waits;

namespace Theseus.App.ViewModels;

/// <summary>
/// The stores the shell reads and writes, made over the folders given and reporting to the board's store notice, so the
/// shell is handed them and opens none itself. Each wave-2 feature takes its own stores from here as it moves them.
/// </summary>
public sealed class ShellStores
{
    /// <summary>Opens every store under <paramref name="folders"/>.</summary>
    public ShellStores(ShellFolders folders, IClock clock, StoreHealth health)
    {
        CardEvents = new CardEventLog(Path.Combine(folders.Data, "card-events.jsonl"));
        OwnerEvents = new OwnerEventLog(Path.Combine(folders.Data, "owner-events.jsonl"));
        StartRequests = new StartRequestBook(new StartRequestStore(Path.Combine(folders.Data, "start-requests.json"), health), clock);
        StopRequests = new StopRequestStore(folders.StopRequests);
        Tells = new StopRequestStore(folders.Tells);
        Questions = new OwnerQuestionStore(folders.OwnerQuestions);
        Prompts = new PermissionPromptStore(folders.PermissionPrompts);
        ReportsOpened = new ReportsOpened(Path.Combine(folders.Data, "reports-opened.json"), health);
        RememberedProjects = new RememberedProjects(Path.Combine(folders.Data, "project-members.json"), health);
        Acceptances = new SpecAcceptanceStore(Path.Combine(folders.Data, "spec-acceptances.json"), health);
        Reported = new ReportedAcceptanceStore(Path.Combine(folders.Data, "reported-acceptances.json"), health);
        PieceIds = new PieceIdBook(Path.Combine(folders.Data, "piece-ids.json"), health: health);
        LeftPaused = new LeftPaused(Path.Combine(folders.Data, "left-paused.json"), health);
        WorkflowActivity = new WorkflowActivityReader(folders.ClaudeProjects);
        WorkflowRuns = new WorkflowRunReader(folders.ClaudeProjects);
    }

    /// <summary>What happened to each card, as its details show.</summary>
    public CardEventLog CardEvents { get; }

    /// <summary>What the owner did that a session is told of.</summary>
    public OwnerEventLog OwnerEvents { get; }

    /// <summary>Sessions' requests to start cards the owner paused.</summary>
    public StartRequestBook StartRequests { get; }

    /// <summary>Stop requests, shared with the hook.</summary>
    public StopRequestStore StopRequests { get; }

    /// <summary>Text waiting for a session's next turn.</summary>
    public StopRequestStore Tells { get; }

    /// <summary>The questions sessions have open for the owner.</summary>
    public OwnerQuestionStore Questions { get; }

    /// <summary>The prompts sessions are stopped at.</summary>
    public PermissionPromptStore Prompts { get; }

    /// <summary>Which reports the owner has opened.</summary>
    public ReportsOpened ReportsOpened { get; }

    /// <summary>Each project's members, remembered while its file does not read.</summary>
    public RememberedProjects RememberedProjects { get; }

    /// <summary>Specs the owner accepted.</summary>
    public SpecAcceptanceStore Acceptances { get; }

    /// <summary>Acceptances already reported to a session.</summary>
    public ReportedAcceptanceStore Reported { get; }

    /// <summary>The ids given to project pieces.</summary>
    public PieceIdBook PieceIds { get; }

    /// <summary>Cards left paused, so a later look can tell.</summary>
    public LeftPaused LeftPaused { get; }

    /// <summary>The workflow activity of each session.</summary>
    public WorkflowActivityReader WorkflowActivity { get; }

    /// <summary>Each session's workflow runs.</summary>
    public WorkflowRunReader WorkflowRuns { get; }
}
