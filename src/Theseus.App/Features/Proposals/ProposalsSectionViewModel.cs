using System.Collections.ObjectModel;
using System.IO;
using Theseus.App.Features.Inbox;
using Theseus.App.ViewModels;
using Theseus.Core.Diagnostics;
using Theseus.Core.Proposals;

namespace Theseus.App.Features.Proposals;

/// <summary>Where the card on show came from, when it was made from a proposal. A record, so an unchanged one is not redrawn.</summary>
public sealed record ProposalOriginView(string Heading, string ProposerKey, IReadOnlyList<string> DoneCriteria, string Brief, string ReportAsked)
{
    public bool HasReportAsked => ReportAsked.Length > 0;

    public static ProposalOriginView From(ProposalOrigin origin, string? proposerTitleNow)
    {
        ArgumentNullException.ThrowIfNull(origin);

        string proposer = proposerTitleNow is null
            ? $"\"{origin.ProposerTitle}\" ({origin.ProposerKey}, no longer on the board)"
            : $"\"{proposerTitleNow}\" ({origin.ProposerKey})";

        return new ProposalOriginView($"Proposed by {proposer} as a {ProposalText.Describe(origin.Kind)} card", origin.ProposerKey,
            origin.DoneCriteria, origin.Brief, origin.ReportBack ?? string.Empty);
    }
}

/// <summary>One proposal the card on show made. A record, so an unchanged one is not redrawn.</summary>
/// <param name="MadeCardKey">The card it became while that card is on the board, or null.</param>
public sealed record ProposalDrawerItem(string Id, string Heading, string Outcome, string Report, string? MadeCardKey)
{
    public bool HasOutcome => Outcome.Length > 0;

    public bool HasReport => Report.Length > 0;

    public bool CanOpenCard => MadeCardKey is not null;

    public static ProposalDrawerItem From(ProposalView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        Proposal proposal = view.Proposal;
        string became = $"Became card \"{proposal.MadeCardTitle}\" ({proposal.MadeCardKey})";
        string outcome = proposal.State switch
        {
            ProposalState.Waiting => "Waiting for you in the Inbox.",
            ProposalState.Approved when !view.MadeCardOnBoard => $"{became}: card removed.",
            ProposalState.Approved when proposal.StartProblem is { } problem => $"{became}. {problem}",
            ProposalState.Approved => $"{became}.",
            ProposalState.Rejected => proposal.OwnerNote is { } note ? $"Rejected. Note: {note}" : "Rejected.",
            _ => "Withdrawn by the session.",
        };
        string report = proposal switch
        {
            { State: not ProposalState.Approved } => string.Empty,
            { Report: null } => "No report has come back.",
            { Report: { File: { } file } sent } => $"Report: {sent.Text}\nFile: {file}",
            { Report: { } sent } => $"Report: {sent.Text}",
        };

        return new ProposalDrawerItem(proposal.Id,
            $"\"{proposal.Title}\" ({ProposalText.Describe(proposal.Kind)}, {ProposalText.Describe(proposal.State)})", outcome, report,
            view.MadeCardOnBoard ? proposal.MadeCardKey : null);
    }
}

/// <summary>What a refresh read for the drawer's card.</summary>
public sealed record ProposalsOfCard(ProposalOriginView? Origin, IReadOnlyList<ProposalView> Proposals);

/// <summary>
/// The drawer's Proposals section: who proposed the card on show, with what done means and the brief,
/// and the proposals the card itself made with what became of each.
/// </summary>
public sealed class ProposalsSectionViewModel : ObservableObject
{
    private readonly Func<string, CancellationToken, Task<ProposalsOfCard>> _read;
    private readonly Action<string> _openFile;
    private volatile string? _cardKey;
    private ProposalOriginView? _origin;
    private string _failure = string.Empty;

    /// <param name="read">Reads a card's proposals and origin. Awaited from the UI thread; does its work off it.</param>
    public ProposalsSectionViewModel(Func<string, CancellationToken, Task<ProposalsOfCard>> read, Action<string> openFile, Action<string> openCard)
    {
        _read = read;
        _openFile = openFile;

        OpenBriefCommand = new InboxCommand(_ => OpenBrief(), _ => _origin is not null);
        OpenCardCommand = new InboxCommand(
            key =>
            {
                openCard((string)key!);

                return Task.CompletedTask;
            },
            key => key is string);
    }

    /// <summary>The card on show, or null. Written on the UI thread, read by the refresh participant.</summary>
    public string? CardKey => _cardKey;

    public InboxCommand OpenBriefCommand { get; }

    public InboxCommand OpenCardCommand { get; }

    public ProposalOriginView? Origin
    {
        get => _origin;
        private set
        {
            if (Set(ref _origin, value))
            {
                Raise(nameof(HasOrigin));
                OpenBriefCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasOrigin => _origin is not null;

    public ObservableCollection<object> Proposals { get; } = [];

    public bool HasProposals => Proposals.Count > 0;

    public bool IsEmpty => _origin is null && Proposals.Count == 0;

    public string Failure
    {
        get => _failure;
        private set
        {
            if (Set(ref _failure, value))
            {
                Raise(nameof(HasFailure));
            }
        }
    }

    public bool HasFailure => _failure.Length > 0;

    /// <summary>Follows the drawer to another card and loads its proposals. Call on the UI thread.</summary>
    public async Task ShowCardAsync(string? cardKey, CancellationToken cancellationToken)
    {
        _cardKey = string.IsNullOrEmpty(cardKey) ? null : cardKey;

        if (_cardKey is not { } key)
        {
            Show(null, new ProposalsOfCard(null, []));

            return;
        }

        try
        {
            Show(key, await _read(key, cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            TheseusLog.Error(exception, "Could not read the proposals of {Card}", key);
            Failure = $"Could not read this card's proposals: {exception.Message}";
        }
    }

    /// <summary>Shows what was read for a card, unless the drawer has moved to another card since.</summary>
    public void Show(string? cardKey, ProposalsOfCard read)
    {
        ArgumentNullException.ThrowIfNull(read);

        if (!string.Equals(cardKey, _cardKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Failure = string.Empty;
        Origin = read.Origin;
        InPlace.Update(Proposals, [.. read.Proposals.Select(ProposalDrawerItem.From)]);
        Raise(nameof(HasProposals));
        Raise(nameof(IsEmpty));
    }

    private Task OpenBrief()
    {
        if (_origin is not { } origin)
        {
            return Task.CompletedTask;
        }

        try
        {
            _openFile(origin.Brief);
            Failure = string.Empty;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Failure = $"Could not open {origin.Brief}: {exception.Message}";
        }

        return Task.CompletedTask;
    }
}
