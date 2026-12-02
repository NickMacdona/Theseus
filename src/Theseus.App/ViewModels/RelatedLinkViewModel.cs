using System.Diagnostics;
using System.IO;
using Theseus.Model.Links;
using Theseus.ViewModels.Primitives;

namespace Theseus.App.ViewModels;

/// <summary>
/// One link in the drawer's Related section: what it says, the document it names, and, for an input
/// still waiting, Mark satisfied with a reason. Removing asks twice.
/// </summary>
public sealed class RelatedLinkViewModel : ObservableObject
{
    private readonly Func<string, string, string?> _satisfy;
    private readonly Func<string, string?> _remove;
    private string _reason = "Satisfied by hand";
    private string _refusal = string.Empty;
    private bool _isConfirmingRemove;

    /// <summary>Creates the row for one link.</summary>
    /// <param name="satisfy">Accepts the input by hand for a reason, returning why not if it was refused.</param>
    /// <param name="remove">Removes the link, returning why not if it was refused.</param>
    /// <param name="otherKey">The card at the other end of the link.</param>
    /// <param name="otherTitle">That card's title.</param>
    /// <param name="showOther">Opens that card's details.</param>
    /// <param name="confirm">Confirms the link's report, returning why not if it was refused.</param>
    public RelatedLinkViewModel(Link link, string description, LinkState state,
        Func<string, string, string?> satisfy, Func<string, string?> remove,
        string otherKey, string otherTitle, System.Windows.Input.ICommand showOther, Func<string, string?>? confirm = null)
    {
        Link = link;
        Description = description;
        State = state;
        OtherKey = otherKey;
        OtherTitle = otherTitle;
        ShowOtherCommand = showOther;
        _satisfy = satisfy;
        _remove = remove;

        OpenDocumentCommand = new Command(_ => Open(Document), _ => Document is { } path && File.Exists(path), this);
        SatisfyCommand = new Command(_ => Refusal = _satisfy(link.Id, Reason) ?? string.Empty,
            _ => CanSatisfy && !string.IsNullOrWhiteSpace(Reason), this);
        AskRemoveCommand = new Command(_ => IsConfirmingRemove = true);
        ConfirmRemoveCommand = new Command(_ =>
        {
            IsConfirmingRemove = false;
            Refusal = _remove(link.Id) ?? string.Empty;
        });
        KeepCommand = new Command(_ => IsConfirmingRemove = false);
        ConfirmReportCommand = new Command(_ =>
        {
            if (ReportVerdicts.ConfirmsInOnePress(link.LatestReport?.Verdict) && confirm is not null)
            {
                Refusal = confirm(link.Id) ?? string.Empty;
            }
            else
            {
                Reason = link.LatestReport?.Verdict is { } verdict ? $"Report read; verdict {verdict}" : "Report read; no verdict given";
            }
        }, _ => State == LinkState.Reported, this);
    }

    /// <summary>The link this row shows.</summary>
    public Link Link { get; }

    /// <summary>The link in words, from the card being looked at.</summary>
    public string Description { get; }

    /// <summary>Where the link stands.</summary>
    public LinkState State { get; }

    /// <summary>The card at the other end of the link.</summary>
    public string OtherKey { get; }

    /// <summary>That card's title, which is all a row in the Links tab needs to say.</summary>
    public string OtherTitle { get; }

    /// <summary>Opens the other card's details.</summary>
    public System.Windows.Input.ICommand ShowOtherCommand { get; }

    /// <summary>The state in words.</summary>
    public string StateText => State switch
    {
        LinkState.Waiting => "⧗ waiting",
        LinkState.Reported => $"? reported{(Link.LatestReport?.Verdict is { } verdict ? $", verdict {verdict}" : string.Empty)}, to confirm",
        LinkState.NoReportYet => "ran since, no report yet",
        LinkState.ReportLost => "! report lost",
        LinkState.Satisfied => $"✓ {Link.SatisfiedBy}",
        LinkState.CardMissing => "card missing",
        LinkState.Rejected => $"✗ report rejected: {Link.Rejection?.Reason}",
        _ => string.Empty,
    };

    /// <summary>The document the link names: the hand-over, or the report back.</summary>
    public string? Document => Link.Output;

    /// <summary>Whether the document is still waiting, so it can be accepted by hand.</summary>
    public bool CanSatisfy => State is LinkState.Waiting or LinkState.Reported or LinkState.NoReportYet or LinkState.ReportLost or LinkState.Rejected;

    /// <summary>Whether the writer has reported and the report waits for Confirm.</summary>
    public bool CanConfirm => State == LinkState.Reported;

    /// <summary>The report's summary, for the tooltip: another session's claim, shown as data.</summary>
    public string ReportSummary => Link.LatestReport is { } report
        ? $"Agent-originated, session {report.SessionId}, {report.AtUtc.ToLocalTime():yyyy-MM-dd HH:mm}:{Environment.NewLine}{report.Summary}"
        : string.Empty;

    /// <summary>Confirms a done or go report; any other verdict puts it in the reason box for Mark satisfied.</summary>
    public Command ConfirmReportCommand { get; }

    /// <summary>Why it is satisfied, kept with the link so a hand-satisfied link can be told apart later.</summary>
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

    /// <summary>Whether Remove has been pressed once and waits to be confirmed.</summary>
    public bool IsConfirmingRemove
    {
        get => _isConfirmingRemove;
        private set
        {
            if (Set(ref _isConfirmingRemove, value))
            {
                Raise(nameof(CanAskRemove));
            }
        }
    }

    /// <summary>Whether Remove link is offered, which it is until it has been pressed once.</summary>
    public bool CanAskRemove => !_isConfirmingRemove;

    /// <summary>Opens the document the link names.</summary>
    public Command OpenDocumentCommand { get; }

    /// <summary>Accepts the input by hand.</summary>
    public Command SatisfyCommand { get; }

    /// <summary>Asks to remove the link.</summary>
    public Command AskRemoveCommand { get; }

    /// <summary>Removes the link.</summary>
    public Command ConfirmRemoveCommand { get; }

    /// <summary>Keeps it after all.</summary>
    public Command KeepCommand { get; }

    private static void Open(string? path)
    {
        if (path is not null && File.Exists(path))
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
    }
}
