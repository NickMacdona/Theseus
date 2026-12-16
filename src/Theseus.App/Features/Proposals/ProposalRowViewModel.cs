using System.Collections.ObjectModel;
using System.IO;
using Theseus.App.Features.Inbox;
using Theseus.App.ViewModels;
using Theseus.Core.Diagnostics;
using Theseus.Core.Proposals;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Proposals;

/// <summary>What a proposal row needs of the board around it.</summary>
/// <param name="OpenFile">Opens a file in the program Windows has for it.</param>
/// <param name="OpenCard">Shows a card's drawer, by key.</param>
/// <param name="Notice">Puts a line in the board's notice strip.</param>
/// <param name="Decided">Called with the row once its proposal is no longer waiting.</param>
public sealed record ProposalRowActions(Action<string> OpenFile, Action<string> OpenCard, Action<string> Notice, Action<ProposalRowViewModel> Decided);

/// <summary>
/// One waiting proposal in the Inbox panel: what was proposed, what the owner may change before
/// approving, and Approve and Reject. Kept by identity across refreshes, so what the owner has
/// typed survives one.
/// </summary>
public sealed class ProposalRowViewModel : ObservableObject
{
    private readonly IProposalOwner _owner;
    private readonly IRefreshRequests _refresh;
    private readonly ProposalRowActions _actions;
    private DateTimeOffset _shownUpdate;
    private string _cardTitle = string.Empty;
    private string _age = string.Empty;
    private string _title = string.Empty;
    private string _opening = string.Empty;
    private string _brief = string.Empty;
    private string _issue = string.Empty;
    private string _reportBack = string.Empty;
    private IReadOnlyList<string> _doneCriteria = [];
    private bool _isFork;
    private bool _waitForIt;
    private bool _startNow = true;
    private string _stage = string.Empty;
    private string _area = string.Empty;
    private string _note = string.Empty;
    private string _failure = string.Empty;
    private bool _isBusy;
    private bool _isExpanded;

    public ProposalRowViewModel(Proposal proposal, IProposalOwner owner, IRefreshRequests refresh, ProposalRowActions actions)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        _owner = owner;
        _refresh = refresh;
        _actions = actions;
        Id = proposal.Id;
        CardKey = proposal.CardKey;

        ApproveCommand = new InboxCommand(_ => ApproveAsync(), _ => !IsBusy && !string.IsNullOrWhiteSpace(Title));
        RejectCommand = new InboxCommand(_ => RejectAsync(), _ => !IsBusy);
        OpenBriefCommand = new InboxCommand(_ => OpenBrief(), _ => true);
        OpenCardCommand = new InboxCommand(
            _ =>
            {
                _actions.OpenCard(CardKey);

                return Task.CompletedTask;
            },
            _ => true);
    }

    public string Id { get; }

    /// <summary>The proposing card.</summary>
    public string CardKey { get; }

    public InboxCommand ApproveCommand { get; }

    public InboxCommand RejectCommand { get; }

    public InboxCommand OpenBriefCommand { get; }

    public InboxCommand OpenCardCommand { get; }

    public ObservableCollection<string> Stages { get; } = [];

    public ObservableCollection<string> Areas { get; } = [];

    public bool HasAreas => Areas.Count > 1;

    public string CardTitle
    {
        get => _cardTitle;
        private set => Set(ref _cardTitle, value);
    }

    public string Age
    {
        get => _age;
        private set => Set(ref _age, value);
    }

    /// <summary>The new card's title. The owner may change it before approving.</summary>
    public string Title
    {
        get => _title;
        set
        {
            if (Set(ref _title, value))
            {
                ApproveCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string Opening
    {
        get => _opening;
        private set => Set(ref _opening, value);
    }

    public string Brief
    {
        get => _brief;
        private set => Set(ref _brief, value);
    }

    public string Issue
    {
        get => _issue;
        private set
        {
            if (Set(ref _issue, value))
            {
                Raise(nameof(HasIssue));
            }
        }
    }

    public bool HasIssue => _issue.Length > 0;

    public string ReportBack
    {
        get => _reportBack;
        private set
        {
            if (Set(ref _reportBack, value))
            {
                Raise(nameof(HasReportBack));
            }
        }
    }

    public bool HasReportBack => _reportBack.Length > 0;

    public IReadOnlyList<string> DoneCriteria
    {
        get => _doneCriteria;
        private set => Set(ref _doneCriteria, value);
    }

    /// <summary>Fork of the proposer's session, or a fresh session. The owner may change it before approving.</summary>
    public bool IsFork
    {
        get => _isFork;
        set
        {
            if (Set(ref _isFork, value))
            {
                Raise(nameof(IsFresh));
                Raise(nameof(KindLabel));
            }
        }
    }

    public bool IsFresh
    {
        get => !_isFork;
        set => IsFork = !value;
    }

    public string KindLabel => _isFork ? "fork of the proposer's session" : "fresh session";

    public bool WaitForIt
    {
        get => _waitForIt;
        set => Set(ref _waitForIt, value);
    }

    public bool StartNow
    {
        get => _startNow;
        set => Set(ref _startNow, value);
    }

    public string Stage
    {
        get => _stage;
        set => Set(ref _stage, value);
    }

    public string Area
    {
        get => _area;
        set => Set(ref _area, value);
    }

    /// <summary>The owner's optional note on a rejection.</summary>
    public string Note
    {
        get => _note;
        set => Set(ref _note, value);
    }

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

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                Raise(nameof(CanEdit));
                ApproveCommand.RaiseCanExecuteChanged();
                RejectCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool CanEdit => !_isBusy;

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    /// <summary>
    /// Brings the row up to the proposal as stored. What the owner may edit is reset only when the
    /// session changed the proposal since it was last shown. Call on the UI thread.
    /// </summary>
    public void Update(
        Proposal proposal,
        string cardTitle,
        string? cardStage,
        string? cardArea,
        IReadOnlyList<string> stages,
        IReadOnlyList<string> areas,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        CardTitle = cardTitle;
        Age = InboxAge.Format(nowUtc - proposal.CreatedUtc);
        Fill(Stages, stages);
        Fill(Areas, areas);
        Raise(nameof(HasAreas));

        if (proposal.UpdatedUtc == _shownUpdate)
        {
            return;
        }

        _shownUpdate = proposal.UpdatedUtc;
        Title = proposal.Title;
        Opening = proposal.Opening;
        Brief = proposal.Brief;
        Issue = proposal.Issue ?? string.Empty;
        ReportBack = proposal.ReportBack ?? string.Empty;
        DoneCriteria = proposal.DoneCriteria;
        IsFork = proposal.Kind == ProposalKind.Fork;
        WaitForIt = proposal.WaitForIt;
        Stage = cardStage is not null && stages.Contains(cardStage) ? cardStage : stages.FirstOrDefault() ?? string.Empty;
        Area = cardArea is not null && areas.Contains(cardArea) ? cardArea : areas.FirstOrDefault() ?? string.Empty;
    }

    private async Task ApproveAsync()
    {
        IsBusy = true;
        Failure = string.Empty;

        try
        {
            ApprovalChoices choices = new(Title.Trim(), IsFork ? ProposalKind.Fork : ProposalKind.Fresh, Blank(Stage), Blank(Area), StartNow,
                WaitForIt);
            ApprovalOutcome outcome = await Task.Run(() => _owner.ApproveAsync(CardKey, Id, choices, CancellationToken.None));

            if (outcome.Refusal is { } refusal)
            {
                Failure = refusal;

                return;
            }

            _actions.Decided(this);

            if (outcome.Problems.Count > 0)
            {
                _actions.Notice(string.Join(" ", outcome.Problems));
            }
        }
        catch (Exception exception)
        {
            // The window's edge: the failure is shown beside the button that caused it, not thrown into the dispatcher.
            TheseusLog.Error(exception, "Could not approve proposal {Proposal} of {Card}", Id, CardKey);
            Failure = $"Could not approve proposal {Id}: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
            _refresh.Request("a proposal was approved");
        }
    }

    private async Task RejectAsync()
    {
        IsBusy = true;
        Failure = string.Empty;

        try
        {
            string note = Note;
            ApprovalOutcome outcome = await Task.Run(() => _owner.RejectAsync(CardKey, Id, note, CancellationToken.None));

            if (outcome.Refusal is { } refusal)
            {
                Failure = refusal;

                return;
            }

            _actions.Decided(this);
        }
        catch (Exception exception)
        {
            TheseusLog.Error(exception, "Could not reject proposal {Proposal} of {Card}", Id, CardKey);
            Failure = $"Could not reject proposal {Id}: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
            _refresh.Request("a proposal was rejected");
        }
    }

    private Task OpenBrief()
    {
        try
        {
            _actions.OpenFile(Brief);
            Failure = string.Empty;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Failure = $"Could not open {Brief}: {exception.Message}";
        }

        return Task.CompletedTask;
    }

    private static string? Blank(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static void Fill(ObservableCollection<string> shown, IReadOnlyList<string> wanted)
    {
        if (shown.SequenceEqual(wanted))
        {
            return;
        }

        shown.Clear();

        foreach (string value in wanted)
        {
            shown.Add(value);
        }
    }
}
