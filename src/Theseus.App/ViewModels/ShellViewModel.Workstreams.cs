using System.Diagnostics;
using System.IO;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Model.Stopping;

namespace Theseus.App.ViewModels;

public sealed partial class ShellViewModel
{
    private readonly PullRequestResolver _pullRequests;
    private readonly HashSet<string> _handoffWriteFailures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Opens a Jira issue in the browser.</summary>
    public Command OpenJiraCommand { get; }

    /// <summary>Opens a pull request in the browser.</summary>
    public Command OpenPullRequestCommand { get; }

    /// <summary>Archives the ticked cards that have no session running; not while the archive is showing (W27, B6).</summary>
    public ReasonedCommand ArchiveSelectedCommand { get; }

    /// <summary>Restores the ticked cards, while the archive is showing: Archive's fixed pair (W30).</summary>
    public ReasonedCommand RestoreSelectedCommand { get; }

    /// <summary>
    /// Shows a card that has just been clicked in the properties panel, if that panel is open, so it
    /// follows the selection the way a reading pane does.
    /// </summary>
    public void Clicked(WorkstreamCardViewModel card)
    {
        if (Drawer.IsOpen && Chosen() is { Count: 1 } chosen)
        {
            ShowCard(chosen[0]);
        }
    }

    /// <summary>Marks the ticked cards paused.</summary>
    public ReasonedCommand MarkSelectedPausedCommand { get; }

    /// <summary>Marks the ticked cards blocked.</summary>
    public ReasonedCommand MarkSelectedBlockedCommand { get; }

    /// <summary>Takes the paused and blocked marks off the ticked cards.</summary>
    public ReasonedCommand ClearSelectedMarksCommand { get; }

    /// <summary>Opens a card in the detail drawer.</summary>
    public Command SelectCardCommand { get; }

    /// <summary>Opens a card's details on its Links tab, from its link line or the Chains panel.</summary>
    public Command ShowCardLinksCommand { get; }

    /// <summary>Puts one workstream away from the card itself, or brings it back.</summary>
    public Command ArchiveCardCommand { get; }

    /// <summary>
    /// Archives each ticked card that has no session, or restores it when the archive is showing.
    /// A card with a session running is left alone, as Archive on the card itself does.
    /// </summary>
    private void ArchiveSelected()
    {
        IReadOnlyList<WorkstreamCardViewModel> chosen = Chosen();
        List<WorkstreamCardViewModel> quiet = chosen.Where(card => !card.IsLive).ToList();
        bool restoring = Board.ShowArchived;

        foreach (WorkstreamCardViewModel? card in quiet)
        {
            Board.SetArchived(card, !restoring);
        }

        Refresh();

        int skipped = chosen.Count - quiet.Count;
        string done = restoring ? $"Restored {quiet.Count}." : $"Archived {quiet.Count}.";

        Notice = (skipped == 0 ? done : $"{done} Left {skipped} alone because a session is running.") + ProjectsSkipped()
                 + (restoring ? string.Empty : OfferWorktreeRemoval(quiet));
    }

    /// <summary>
    /// The pause button: a running session is stopped with a handoff and its card marked paused, so
    /// starting it again asks first; a card with no session has its paused mark turned on or off.
    /// </summary>
    /// <summary>The cards a card's menu acts on: the selection when this card is in it, else this card.</summary>
    private IReadOnlyList<WorkstreamCardViewModel> Targets(WorkstreamCardViewModel card) =>
        card.IsSelected && Chosen() is { Count: > 1 } chosen ? chosen : [card];

    /// <summary>Marks several cards at once, refreshing once rather than per card.</summary>
    private void SetFlagsOn(IReadOnlyList<WorkstreamCardViewModel> cards, Func<Workstream, Workstream> flag)
    {
        foreach (WorkstreamCardViewModel card in cards)
        {
            card.Workstream = flag(card.Workstream);
            Board.Persist(card);
            Drawer.Reload(card);
        }

        Refresh();
    }

    /// <summary>
    /// The menu's Pause or Unpause, for every card it acts on: pausing stops each running session with
    /// a handoff and marks every card paused; unpausing clears the mark.
    /// </summary>
    private void PauseAll(IReadOnlyList<WorkstreamCardViewModel> cards, bool pause)
    {
        if (!pause)
        {
            SetFlagsOn(cards, workstream => workstream with { IsPaused = false });

            return;
        }

        // Pausing stops a live session, so a card of a running project is asked about as its ■ is (review of PR 2, finding 3).
        if (!RunCommands.Allowed([.. cards.Where(card => card.IsLive)], "Stop"))
        {
            return;
        }

        IReadOnlyList<StopStep> steps = StepsFor([.. cards.Where(card => card.IsLive)]);

        SetFlagsOn(cards, workstream => workstream with { IsPaused = true });

        if (steps.Count > 0)
        {
            BeginStop(steps);
        }
    }

    private void Pause(WorkstreamCardViewModel card)
    {
        if (card.IsLive)
        {
            if (!RunCommands.Allowed([card], "Stop"))
            {
                return;
            }

            SetFlags(card, card.Workstream with { IsPaused = true });
            BeginStop(CardSteps(card));

            return;
        }

        SetFlags(card, card.Workstream with { IsPaused = !card.Workstream.IsPaused });
    }

    private void MarkSelected(Func<Workstream, Workstream> mark, string said)
    {
        IReadOnlyList<WorkstreamCardViewModel> chosen = Chosen();

        foreach (WorkstreamCardViewModel card in chosen)
        {
            card.Workstream = mark(card.Workstream);
            Board.Persist(card);
        }

        Refresh();
        Notice = (chosen.Count == 1 ? $"{chosen[0].Title} is {said}." : $"{chosen.Count} cards are {said}.") + ProjectsSkipped();
    }

    /// <summary>Finds the pull requests each workstream mentions and where they live.</summary>
    public void SyncPullRequests()
    {
        string jiraBase = _settings.Read().JiraBaseUrl;

        foreach (WorkstreamCardViewModel card in Board.Cards)
        {
            IReadOnlyList<WorkItem> recorded = WorkItems?.For(card.Key) ?? [];

            // The card's repos are found once per refresh and used for both its PR links and its branch line.
            IReadOnlyList<CardRepo> repos = CardRepos.Read(card.Workstream.AddDirectories);
            card.Repos = repos;
            card.PullRequests = _pullRequests.Resolve(card.Workstream, [.. repos.Select(repo => repo.Path)]);
            BranchLine line = BranchLines.For(card.Workstream.WorkingDirectory, repos);
            card.Branch = line.Text;
            card.BranchTooltip = line.Tooltip;
            card.BranchesDiffer = line.Differs;
            card.SetItems(
                CardItemRows.Jira(card.JiraKeys, recorded, jiraBase, key => WorkItems?.TitleOf(WorkItemKind.Jira, key)),
                CardItemRows.PullRequests(card.PullRequests, recorded, number => WorkItems?.TitleOf(WorkItemKind.PullRequest, number)));
            card.StatusRepos = card.IsArchived ? [] : StatusRepos(card.Workstream.WorkingDirectory, repos);
        }

        if (CiStatus is { } ci)
        {
            ci.SetRepositories([.. Board.Cards.SelectMany(card => card.StatusRepos)
                .Select(repo => Theseus.Model.CiStatus.GitHubRepoRef.FromRemote(repo.Origin))
                .OfType<Theseus.Model.CiStatus.GitHubRepoRef>()]);
        }

        ApplyCiStatus();

        // A search on branches or repos reads them only now they are known (card-search-and-tags item 2).
        if (Board.Search.IsOn)
        {
            Board.Regroup();
        }
    }

    /// <summary>
    /// <summary>
    /// Tells each card what it shares with another that it should not.
    ///
    /// The handover document is the one that matters. Two workstreams resolving to one file is
    /// silent, and it has already happened here: both sessions wrote to it, and the only reason
    /// nothing was lost is that one of them noticed the file changing underneath it. Neither card
    /// could see past itself, and the board — which can see all of them — was not looking.
    /// </summary>
    private void ArchiveCard(object? parameter)
    {
        if (parameter is not WorkstreamCardViewModel card)
        {
            return;
        }

        bool archived = !card.IsArchived;
        string title = card.Title;

        Board.SetArchived(card, archived);
        Refresh();

        Notice = archived
            ? $"Archived {title}. It is under Archived until you restore it."
              + (card.IsLive ? string.Empty : OfferWorktreeRemoval([card]))
            : $"Restored {title}.";
    }

    /// <summary>Makes the moves <see cref="SharedHandoffs.Plan"/> decides (handoff-names AC 1 to 4).</summary>
    private void ResolveSharedHandoffs(Dictionary<WorkstreamCardViewModel, string> handoffs, HashSet<string> busy)
    {
        IReadOnlyList<HandoffMove> moves = SharedHandoffs.Plan(
            [.. handoffs.Select(entry => new HandoffCard(entry.Key.Key, entry.Key.Title, entry.Value,
                !string.IsNullOrWhiteSpace(entry.Key.Workstream.StatusDocumentPath), busy.Contains(entry.Key.Key)))],
            File.Exists, GitWorkingTree.ContainsPublishable, DateOnly.FromDateTime(_clock.UtcNow.LocalDateTime));

        List<string> notices = new List<string>();

        foreach (HandoffMove move in moves)
        {
            WorkstreamCardViewModel card = handoffs.Keys.First(candidate => string.Equals(candidate.Key, move.Key, StringComparison.OrdinalIgnoreCase));

            try
            {
                if (move.PointerText is { } text)
                {
                    File.WriteAllText(move.OwnFile, text + Environment.NewLine, new System.Text.UTF8Encoding(false));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Refresh runs on every registry change: one warning per file, not one per refresh.
                if (_handoffWriteFailures.Add(move.OwnFile))
                {
                    TheseusLog.Warning(exception, "Could not give {Workstream} a handover file of its own at {File}", card.Key, move.OwnFile);
                }

                continue;
            }

            card.Workstream = card.Workstream with { StatusDocumentPath = move.OwnFile };
            Board.Persist(card);
            handoffs[card] = move.OwnFile;

            TheseusLog.Information("{Notice}", move.Notice);
            notices.Add(move.Notice);
        }

        if (notices.Count > 0)
        {
            Notice = string.Join(" · ", notices);
        }
    }

    /// <summary>Tells each card whether its menu offers to rename its handover file to match its title (AC 5).</summary>
    private static void SyncHandoffRenames(Dictionary<WorkstreamCardViewModel, string> handoffs, HashSet<string> busy)
    {
        foreach ((WorkstreamCardViewModel? card, string? file) in handoffs)
        {
            card.HandoffRenameTo = RenameOffer(card, file, handoffs, busy) ?? string.Empty;
        }
    }

    private static string? RenameOffer(
        WorkstreamCardViewModel card, string file, Dictionary<WorkstreamCardViewModel, string> handoffs, HashSet<string> busy)
    {
        string target = HandoffRename.Target(file, card.Title);
        bool shared = handoffs.Any(entry => entry.Key != card && string.Equals(entry.Value, file, StringComparison.OrdinalIgnoreCase));

        return HandoffRename.Offered(file, card.Title, busy.Contains(card.Key), shared, File.Exists(file), File.Exists(target));
    }

    /// <summary>
    /// Moves a card's handover file to the name its title gives, and makes that its handover file: one move, nothing
    /// copied or deleted. Checked again here, since the menu was built at the last refresh (AC 6).
    /// </summary>
    private void RenameHandoff(WorkstreamCardViewModel card)
    {
        Dictionary<WorkstreamCardViewModel, string> handoffs = Board.Cards.ToDictionary(other => other, other => HandoffPath.For(other.Workstream));
        string current = handoffs[card];
        string target = HandoffRename.Target(current, card.Title);

        if (RenameOffer(card, current, handoffs, BusyCards()) is null)
        {
            Warn($"{card.Title}'s handover file was not renamed: its session is running or starting, another card uses the file, "
                     + "the file is missing, or the new name is taken.");

            return;
        }

        try
        {
            HandoffRename.Apply(current, target);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Warning(exception, "Could not rename {Current} to {Target}", current, target);
            Fail($"{card.Title}'s handover file could not be renamed: {exception.Message}");

            return;
        }

        card.Workstream = card.Workstream with { StatusDocumentPath = target };
        Board.Persist(card);

        TheseusLog.Information("Renamed {Workstream}'s handover file from {Current} to {Target}", card.Key, current, target);
        Notice = $"Renamed {card.Title}'s handover file to {Path.GetFileName(target)}.";
        Refresh();
    }

    private void SyncClashes(Dictionary<WorkstreamCardViewModel, string> handoffs)
    {
        List<WorkstreamCardViewModel> cards = handoffs.Keys.ToList();

        IReadOnlyList<WorkstreamClash> clashes = WorkstreamOverlap.Find(
            [.. cards.Select(card => (card.Key, (string?)handoffs[card], card.JiraKeys))],
            Chains?.LinkedPairs);

        foreach (WorkstreamCardViewModel? card in cards)
        {
            card.Clash = WorkstreamOverlap.Describe(card.Key, clashes);
            card.LinkedShare = WorkstreamOverlap.DescribeLinked(card.Key, clashes);
        }
    }

    // A card's board actions on its box in the view.
    private IReadOnlyList<PieceActionViewModel> CardActionsOf(PieceOfWork piece)
    {
        if (Board.Card(piece.CardKey) is not { } card)
        {
            return [];
        }

        List<PieceActionViewModel> actions = new List<PieceActionViewModel>();
        bool canArchive = ArchiveCardCommand.CanExecute(card);
        string verb = card.IsArchived ? "Restore" : "Archive";
        actions.Add(new PieceActionViewModel(verb, () => ArchiveCardCommand.Execute(card), canArchive,
            !canArchive ? $"{card.Title} has a session: stop it before archiving it"
            : card.IsArchived ? $"Restore {card.Title} to the board" : $"Archive {card.Title}: it leaves the board"));

        if (piece.IsListed && card.RemoveFromProjectCommand is { } remove)
        {
            actions.Add(new PieceActionViewModel("Remove from project", () => remove.Execute(null), remove.CanExecute(null),
                $"Take {card.Title}'s rows out of the project file"));
        }
        else if (!piece.IsListed && piece.ParentTitle is { } parent && piece.ParentCardKey is { } parentCard
                 && Chains?.AllLinks.FirstOrDefault(link => link.IsActive && link.Kind == LinkKind.HandsOver
                                                            && string.Equals(link.From, parentCard, StringComparison.OrdinalIgnoreCase)
                                                            && string.Equals(link.To, card.Key, StringComparison.OrdinalIgnoreCase)) is { } handOver)
        {
            actions.Add(new PieceActionViewModel($"Unlink from {parent}", () =>
            {
                if (Chains.RemoveHandOver(handOver.From, handOver.To) is { } refused)
                {
                    Warn(refused);
                }
            }, toolTip: $"Remove the hand-over that shows {card.Title} under {parent}"));
        }

        actions.Add(ShowTheCard.For(card, shown => ShowCard(shown, DrawerTab.Overview)));

        return actions;
    }

    private IReadOnlyList<Workstream> Workstreams() =>
        [.. Board.Cards.Select(card => card.Workstream)];

    private void ShowCard(object? parameter) => ShowCard(parameter, DrawerTab.Overview);

    private void ShowCard(object? parameter, DrawerTab tab)
    {
        if (parameter is not WorkstreamCardViewModel card)
        {
            return;
        }

        Board.Select(card);
        Drawer.Show(card, tab);

        if (ReferenceEquals(Drawer.Card, card))
        {
            Chains?.ShowFor(card.Key);
        }
    }

    private void SetFlags(WorkstreamCardViewModel card, Workstream flagged)
    {
        card.Workstream = flagged;
        Board.Persist(card);
        Drawer.Reload(card);
        Refresh();
    }

    private static void OpenPullRequest(object? parameter)
    {
        if (parameter is PullRequestLink { Url: { } url })
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
    }

    private void OpenJira(object? parameter)
    {
        if (parameter is not string key)
        {
            return;
        }

        if (JiraSite.IssueUrl(_settings.Read().JiraBaseUrl, key) is { } url)
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

            return;
        }

        Warn(string.IsNullOrWhiteSpace(_settings.Read().JiraBaseUrl)
            ? $"Set your Jira address in Settings to open {key}."
            : $"{key} does not look like an issue in the configured Jira.");
    }
}
