using System.Globalization;
using System.IO;
using Theseus.Model.Links;
using Theseus.Model.Markdown;
using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;

namespace Theseus.App.ViewModels;

/// <summary>
/// Where reports are read and decided. Each opens in the Report window; the gate rule says whether the user decides it
/// there or Theseus accepts it between steps. Accepting an objective's finished report ticks what it delivered and marks
/// the objective Done once every criterion is ticked; sending a report or a spec back needs a reason, which goes to the card as its next instruction.
/// On the UI thread.
/// </summary>
public sealed class ReportDesk
{
    private const string Report = "report";
    private readonly ReportDeskShell _shell;
    private readonly SentBackBook _sentBack;
    private readonly ReportGate _gate = new();

    /// <summary>Creates the desk over what it asks of the shell and the send-backs it keeps.</summary>
    public ReportDesk(ReportDeskShell shell, SentBackBook sentBack)
    {
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _sentBack = sentBack ?? throw new ArgumentNullException(nameof(sentBack));
    }

    /// <summary>Shows a Report window. Set by the app; null leaves the report opened in its editor.</summary>
    public Action<ReportWindowViewModel>? Show { get; set; }

    /// <summary>Where projects' overview reports are made and shown; set by the app.</summary>
    public OverviewDesk? Overviews { get; set; }

    /// <summary>What a card shows until it reports again, or null.</summary>
    public string? SentBackLine(string cardKey) => _sentBack.Of(cardKey)?.CardLine;

    /// <summary>Opens the report on a link in the Report window.</summary>
    public void Open(string linkId)
    {
        if (_shell.Links().FirstOrDefault(link => link.Id == linkId) is not { LatestReport: { } report } link)
        {
            return;
        }

        if (Show is not { } show)
        {
            _shell.OpenFile(report.Document);

            return;
        }

        ReportWindowViewModel model = new(ToRead(link, report), Accept, SendBack, _shell.OpenFile);
        show(model);
        _ = model.LoadAsync(Read);
    }

    /// <summary>Whether the user is the one to accept the report on a link: the board lists it for him only then.</summary>
    public bool IsOwnersToAccept(Link link) => GateOf(link) == ReportGateKind.Owner;

    /// <summary>A card has reported: its send-back is answered, and Theseus accepts what the gate rule gives it.</summary>
    public void Reported(string cardKey)
    {
        _sentBack.Answered(cardKey);
        ChecksPassed(cardKey);
    }

    /// <summary>A spec or rule the card wrote was accepted: a spec or rule sent back is answered.</summary>
    public void SpecAccepted(string? cardKey)
    {
        if (cardKey is not null && _sentBack.Of(cardKey) is { What: not Report })
        {
            _sentBack.Answered(cardKey);
        }
    }

    /// <summary>A pass of the card's checks finished: its report waiting on them is accepted if they now agree.</summary>
    public void ChecksPassed(string cardKey)
    {
        foreach (Link link in _shell.Links().Where(link => link.IsActive && Same(link.From, cardKey) && IsPending(link)).ToList())
        {
            if (GateOf(link) != ReportGateKind.Theseus)
            {
                continue;
            }

            string? text = link.LatestReport is { } report ? Read(report.Document) : null;

            if (_shell.DiagramFaultsIn is { } faultsIn && text is not null
                && MarkdownParser.Blocks(text).Any(block => block.Kind == MarkdownBlockKind.Diagram))
            {
                _ = AcceptWhenDiagramsDrawAsync(cardKey, link, faultsIn(text));
            }
            else
            {
                AcceptBetweenSteps(cardKey, link);
            }
        }
    }

    // A broken diagram never blocks the user, but Theseus does not accept on the user's behalf a report whose diagrams do not draw;
    // when they cannot be checked here, the report is accepted as if it had none.
    private async Task AcceptWhenDiagramsDrawAsync(string cardKey, Link link, Task<IReadOnlyList<DiagramFault>> checking)
    {
        IReadOnlyList<DiagramFault> faults;

        try
        {
            faults = await checking;
        }
        catch (Exception failed) when (failed is DiagramDrawingUnavailableException or IOException or UnauthorizedAccessException)
        {
            faults = [];
        }

        if (faults.Count > 0)
        {
            _shell.Notice($"{_shell.TitleOf(cardKey)}'s report was not accepted between steps: {faults[0].Sentence}");

            return;
        }

        AcceptBetweenSteps(cardKey, link);
    }

    private void AcceptBetweenSteps(string cardKey, Link link)
    {
        if (_shell.AcceptBetweenSteps(link.Id) is { } refusal)
        {
            _shell.Notice($"{_shell.TitleOf(cardKey)}'s report was not accepted between steps: {refusal}");
        }
    }

    /// <summary>
    /// A report was accepted: an objective's finished report ticks what it delivered, and marks the objective Done once
    /// every criterion is ticked.
    /// </summary>
    public void Confirmed(Link link)
    {
        ArgumentNullException.ThrowIfNull(link);

        if (link.Kind != LinkKind.ReportsBack || link.LatestReport is not { } report || PlaceOf(link.From) is not { } place
            || place.Objective is not { } objective || !_gate.IsFinished(link, objective, _shell.Links())
            || Read(report.Document) is not { } text)
        {
            return;
        }

        try
        {
            FinishedReportOutcome outcome = new AcceptFinishedReport(_shell.WriteProjectFile, _shell.PieceEvents())
                .Accepted(place.Project, objective.Number, report.Document, text, DateOnly.FromDateTime(_shell.Now().LocalDateTime));
            string ticked = outcome.Ticks.Ticked.Count.ToString(CultureInfo.InvariantCulture);
            _shell.Notice(outcome.IsDone
                ? $"Objective {objective.Number} is Done; {ticked} of its criteria ticked from the report."
                : $"{ticked} of objective {objective.Number}'s criteria ticked from the report; it is not marked Done while {outcome.NotTicked.ToString(CultureInfo.InvariantCulture)} {(outcome.NotTicked == 1 ? "is" : "are")} not ticked.");
        }
        catch (ProjectEditRefusedException refused)
        {
            _shell.Notice($"The report was accepted, but objective {objective.Number} could not be marked Done: {refused.Message}");
        }
    }

    /// <summary>Sends a spec or rule back to the card that wrote it; what was done, for the window.</summary>
    public string SendBackSpec(SpecAtGate spec, string reason)
    {
        ArgumentNullException.ThrowIfNull(spec);

        return SendBackTo(_shell.CardOfPiece(spec.Project, spec.Slug), spec.IsRule ? "rule" : "spec", reason, null);
    }

    private string? Accept(string linkId) => _shell.Confirm(linkId);

    private SendBackOutcome SendBack(string linkId, string reason)
    {
        if (_shell.Links().FirstOrDefault(link => link.Id == linkId) is not { } link)
        {
            return new SendBackOutcome("That link is no longer on the board.", string.Empty);
        }

        if (_shell.Reject(linkId, reason) is { } refusal)
        {
            return new SendBackOutcome(refusal, string.Empty);
        }

        return new SendBackOutcome(null, SendBackTo(link.From, Report, reason, link.To));
    }

    private string SendBackTo(string? cardKey, string what, string reason, string? alsoTold)
    {
        if (cardKey is null)
        {
            return "No card works it, so no session was told.";
        }

        SentBack sent = new(cardKey, what, reason, _shell.Now());
        _sentBack.Add(sent);

        if (alsoTold is not null)
        {
            _shell.LogFor(alsoTold, sent.Notice(_shell.TitleOf(cardKey)));
        }

        return _shell.Deliver(cardKey, sent.Instruction);
    }

    private ReportToRead ToRead(Link link, LinkReport report)
    {
        string title = _shell.TitleOf(link.From);
        string? gate = link.SatisfiedUtc is { } satisfied
            ? $"Accepted {satisfied.ToLocalTime():d MMM HH:mm} ({link.SatisfiedBy})."
            : link.ReportIsRejected
                ? $"Sent back: {link.Rejection?.Reason}"
                : GateOf(link) switch
                {
                    ReportGateKind.AfterChecks => "Theseus accepts it once its review and tests converge.",
                    ReportGateKind.Theseus => "Theseus accepts it: a report between steps.",
                    _ => null,
                };
        ProjectObjective? finished = link.Kind == LinkKind.ReportsBack && PlaceOf(link.From) is { Objective: { } objective }
                                     && _gate.IsFinished(link, objective, _shell.Links())
            ? objective
            : null;
        IReadOnlyList<string> checks = finished is null
            ? []
            : [.. finished.Workstreams.Select(row => row.Workstream).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(step => _shell.ChecksSummaryOf(step) is { } summary ? $"{_shell.TitleOf(step)}: {summary}" : null)
                .OfType<string>()];

        return new ReportToRead(link.Id, title, report.Document, gate, checks) { TicksCriteria = finished is not null };
    }

    private ReportGateKind GateOf(Link link)
    {
        if (link.Kind != LinkKind.ReportsBack || PlaceOf(link.From) is not { } place)
        {
            return ReportGateKind.Owner;
        }

        bool coding = _shell.CheckStepOf(link.From) is not null;
        bool converged = coding && _shell.ChecksConverged(link.From);

        return _gate.Of(link, place.Objective, _shell.Links(), coding, converged);
    }

    private (string Project, ProjectObjective? Objective)? PlaceOf(string cardKey) =>
        _shell.MemberOf(cardKey) is { } member && _shell.ReadingOf(member.Project) is { File: { } file }
            ? (member.Project, file.ObjectiveOf(member.Slug))
            : null;

    private static bool IsPending(Link link) => link.LatestReport is not null && link.SatisfiedUtc is null && !link.ReportIsRejected;

    private static string? Read(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool Same(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
}
