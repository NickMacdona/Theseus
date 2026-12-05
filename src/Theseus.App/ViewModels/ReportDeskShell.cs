using Theseus.Model.Links;
using Theseus.Model.Markdown;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>What the report desk asks of the board, each given by the composition root.</summary>
public sealed class ReportDeskShell
{
    /// <summary>The diagrams in a Markdown text that do not draw; null checks none.</summary>
    public Func<string, Task<IReadOnlyList<DiagramFault>>>? DiagramFaultsIn { get; init; }

    /// <summary>Every link.</summary>
    public required Func<IReadOnlyList<Link>> Links { get; init; }

    /// <summary>Opens a file in its editor.</summary>
    public required Action<string> OpenFile { get; init; }

    /// <summary>Says something on the board's notice line.</summary>
    public required Action<string> Notice { get; init; }

    /// <summary>A card's name, by key.</summary>
    public required Func<string, string> TitleOf { get; init; }

    /// <summary>Accepts a report on the user's behalf between steps; why not, or null.</summary>
    public required Func<string, string?> AcceptBetweenSteps { get; init; }

    /// <summary>Accepts a report as the user; why not, or null.</summary>
    public required Func<string, string?> Confirm { get; init; }

    /// <summary>Rejects a report with the user's reason; why not, or null.</summary>
    public required Func<string, string, string?> Reject { get; init; }

    /// <summary>Applies an edit to a project's file by name, returning the text written.</summary>
    public required Func<string, Func<string, string>, string> WriteProjectFile { get; init; }

    /// <summary>Where criterion ticks are kept, or null.</summary>
    public required Func<PieceEvents?> PieceEvents { get; init; }

    /// <summary>The time now.</summary>
    public required Func<DateTimeOffset> Now { get; init; }

    /// <summary>The key of the card that works a piece, by project and slug, or null.</summary>
    public required Func<string, string, string?> CardOfPiece { get; init; }

    /// <summary>Logs a line for a card's events() without starting or telling its session.</summary>
    public required Action<string, string> LogFor { get; init; }

    /// <summary>Gives a card its next instruction: told when running, else started when it may be; what was done.</summary>
    public required Func<string, string, string> Deliver { get; init; }

    /// <summary>A card's checks summary, or null.</summary>
    public required Func<string, string?> ChecksSummaryOf { get; init; }

    /// <summary>A card's coding step, or null when Theseus does not review and test it.</summary>
    public required Func<string, CheckStepFacts?> CheckStepOf { get; init; }

    /// <summary>Whether a card's last pass of review and tests found nothing to fix.</summary>
    public required Func<string, bool> ChecksConverged { get; init; }

    /// <summary>The project a card belongs to, or null.</summary>
    public required Func<string, ProjectMember?> MemberOf { get; init; }

    /// <summary>A project's file as read, or null.</summary>
    public required Func<string, ProjectFileReading?> ReadingOf { get; init; }
}
