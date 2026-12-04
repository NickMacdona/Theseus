using System.Diagnostics;
using System.IO;
using Theseus.Model.Links;

namespace Theseus.App.ViewModels;

/// <summary>
/// One row under Needs you in the Chains tab: a report waiting for the user, or a report that was never sent by a card he
/// has finished with. A report opens in the Report window, where it is accepted or sent back once read; a lost one is
/// satisfied by hand with a reason. Nothing here starts a session.
/// </summary>
public sealed class NeedsYouRowViewModel : ObservableObject
{
    private readonly Func<string, string, string?> _satisfy;
    private string _reason = string.Empty;
    private string _refusal = string.Empty;
    private bool _isAskingReason;

    /// <summary>Creates the row for one link.</summary>
    /// <param name="heading">"Writer → reader", in titles.</param>
    /// <param name="detail">The verdict and document of a report, or why a report is lost.</param>
    /// <param name="colorHex">The writing card's colour, as the row's left border.</param>
    /// <param name="handoff">The writer's handoff, opened when its report is lost.</param>
    /// <param name="isSetAside">Whether Not yet was pressed on this report, which sorts it last.</param>
    /// <param name="read">Opens the report in the Report window.</param>
    /// <param name="satisfy">Satisfies the link by hand for a reason, returning why not if it was refused.</param>
    /// <param name="notYet">Sets the report aside until it changes.</param>
    public NeedsYouRowViewModel(Link link, LinkState state, string heading, string detail, string colorHex,
        string? handoff, bool isSetAside, Action<string> read, Func<string, string, string?> satisfy,
        Action<NeedsYouRowViewModel> notYet)
    {
        Link = link;
        State = state;
        Heading = heading;
        Detail = detail;
        ColorHex = colorHex;
        Handoff = handoff;
        IsSetAside = isSetAside;
        _satisfy = satisfy;

        OpenReportCommand = new Command(_ => read(link.Id), _ => link.LatestReport?.Document is { } path && File.Exists(path), this);
        OpenHandoffCommand = new Command(_ => Open(handoff), _ => handoff is { } path && File.Exists(path), this);
        AskReasonCommand = new Command(_ =>
        {
            Reason = "Satisfied by hand";
            IsAskingReason = true;
        });
        SatisfyCommand = new Command(_ => Refusal = _satisfy(link.Id, Reason) ?? string.Empty,
            _ => !string.IsNullOrWhiteSpace(Reason), this);
        CancelReasonCommand = new Command(_ => IsAskingReason = false);
        NotYetCommand = new Command(_ => notYet(this), _ => !IsSetAside, this);
    }

    /// <summary>The link this row is about.</summary>
    public Link Link { get; }

    /// <summary>Reported or ReportLost.</summary>
    public LinkState State { get; }

    /// <summary>Whether this is a report waiting to be confirmed, rather than a lost one.</summary>
    public bool IsReported => State == LinkState.Reported;

    /// <summary>Whether this is a lost report.</summary>
    public bool IsLost => State == LinkState.ReportLost;

    /// <summary>The glyph before the heading: ? for a report to confirm, ! for a lost one.</summary>
    public string Glyph => IsReported ? "?" : "!";

    /// <summary>"Writer → reader".</summary>
    public string Heading { get; }

    /// <summary>The verdict, time and document of a report, or why it is lost.</summary>
    public string Detail { get; }

    /// <summary>The writer's colour.</summary>
    public string ColorHex { get; }

    /// <summary>The writer's handoff.</summary>
    public string? Handoff { get; }

    /// <summary>When the report arrived and the session that sent it, for the tooltip.</summary>
    public string Evidence => Link.LatestReport is { } report
        ? $"Agent-originated: sent by session {report.SessionId} at {report.AtUtc.ToLocalTime():yyyy-MM-dd HH:mm}.{Environment.NewLine}{report.Summary}"
        : "No report was sent.";

    /// <summary>Whether Not yet was pressed, so it sorts below the others.</summary>
    public bool IsSetAside { get; }

    /// <summary>
    /// Beside the greyed Not yet, what pressing it did, since a greyed button says nothing; the button
    /// itself keeps its label, because a label never changes with state (baseline W17, W30; finding A8).
    /// </summary>
    public string SetAsideText => IsSetAside ? "Set aside: still unconfirmed" : string.Empty;

    /// <summary>What the reason box asks.</summary>
    public string ReasonQuestion => "Why is it satisfied? Kept with the link.";

    /// <summary>Whether the reason box for Mark satisfied is showing.</summary>
    public bool IsAskingReason
    {
        get => _isAskingReason;
        private set => Set(ref _isAskingReason, value);
    }

    /// <summary>Why the link is satisfied, kept with it.</summary>
    public string Reason
    {
        get => _reason;
        set => Set(ref _reason, value);
    }

    /// <summary>Why the last change was refused, or nothing.</summary>
    public string Refusal
    {
        get => _refusal;
        private set => Set(ref _refusal, value);
    }

    /// <summary>Opens the reported document.</summary>
    public Command OpenReportCommand { get; }

    /// <summary>Opens the writer's handoff.</summary>
    public Command OpenHandoffCommand { get; }

    /// <summary>Opens the reason box for Mark satisfied.</summary>
    public Command AskReasonCommand { get; }

    /// <summary>Satisfies the link for the reason given.</summary>
    public Command SatisfyCommand { get; }

    /// <summary>Closes the reason box.</summary>
    public Command CancelReasonCommand { get; }

    /// <summary>Leaves the report as it is and moves it below the others.</summary>
    public Command NotYetCommand { get; }

    private static void Open(string? path)
    {
        if (path is not null && File.Exists(path))
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
    }
}
