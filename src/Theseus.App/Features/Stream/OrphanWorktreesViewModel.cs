using System.Collections.ObjectModel;
using System.IO;
using Theseus.App.ViewModels;
using Theseus.Core.Cards;
using Theseus.Core.Refresh;
using Theseus.Core.Streams;

namespace Theseus.App.Features.Stream;

/// <summary>
/// The side panel listing worktrees whose card was archived or deleted. Nothing in it is removed
/// until the owner ticks it, and only a clean one can be ticked.
/// </summary>
public sealed class OrphanWorktreesViewModel : ObservableObject
{
    private readonly StreamService _service;
    private readonly IRefreshRequests _refresh;
    private IReadOnlyList<OrphanWorktree> _orphans = [];
    private string _message = string.Empty;

    public OrphanWorktreesViewModel(StreamService service, IRefreshRequests refresh)
    {
        _service = service;
        _refresh = refresh;
        RemoveCommand = new AsyncCommand(RemoveAsync, () => Rows.Any(row => row.IsTicked));
    }

    public ObservableCollection<RemovalRow> Rows { get; } = [];

    public AsyncCommand RemoveCommand { get; }

    public string Summary => Rows.Count == 0
        ? "No orphaned worktrees. A worktree is listed here when its card is archived or deleted."
        : $"{Rows.Count} worktree(s) whose card is archived or gone. Only clean ones can be removed; branches are always kept.";

    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>Call on the UI thread. Keeps the ticks on rows that are still listed.</summary>
    public void Update(IReadOnlyList<OrphanWorktree> orphans, IReadOnlyList<RemovalCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(orphans);
        ArgumentNullException.ThrowIfNull(candidates);

        HashSet<string> ticked = new(Rows.Where(row => row.IsTicked).Select(row => row.Candidate.Worktree), StringComparer.OrdinalIgnoreCase);
        _orphans = orphans;
        Rows.Clear();

        foreach (OrphanWorktree orphan in orphans)
        {
            if (candidates.FirstOrDefault(candidate => StreamPaths.Same(candidate.Worktree, orphan.Path)) is not { } candidate)
            {
                continue;
            }

            Rows.Add(new RemovalRow(candidate, $"{orphan.CardKey} ({orphan.Why})") { IsTicked = ticked.Contains(orphan.Path) });
        }

        Raise(nameof(Summary));
    }

    private async Task RemoveAsync()
    {
        List<OrphanWorktree> ticked = [.. _orphans.Where(orphan => Rows.Any(row => row.IsTicked && StreamPaths.Same(row.Candidate.Worktree, orphan.Path)))];

        try
        {
            RemovalOutcome outcome = await Task.Run(() => _service.RemoveOrphansAsync(ticked, CancellationToken.None)).ConfigureAwait(true);

            Message = string.Join(Environment.NewLine,
                new[] { outcome.Removed.Count == 0 ? null : $"Removed {outcome.Removed.Count} worktree(s). Their branches were kept." }
                    .Concat(outcome.Kept)
                    .Where(line => line is not null));

            foreach (RemovalRow row in Rows.Where(row => outcome.Removed.Any(path => StreamPaths.Same(path, row.Candidate.Worktree))).ToList())
            {
                Rows.Remove(row);
            }
        }
        catch (Exception exception) when (exception is CardDataException or IOException or UnauthorizedAccessException or GitNotFoundException)
        {
            Message = exception.Message;
        }

        Raise(nameof(Summary));
        _refresh.Request("orphaned worktrees removed");
    }
}

/// <summary>The drawer section shown when the feature is turned on but cannot work.</summary>
public sealed record StreamProblemViewModel(string Text);
