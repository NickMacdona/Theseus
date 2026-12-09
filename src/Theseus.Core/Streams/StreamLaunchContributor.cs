using Theseus.Core.Launching;

namespace Theseus.Core.Streams;

/// <summary>
/// Gives a session its card's worktrees. Launch composition is synchronous and runs on the UI
/// thread, so this runs no git and reads no file: it checks what <see cref="StreamBook"/> last saw.
/// Worktrees are made before the launch is composed, by <see cref="StreamLaunchPreparer"/>; one
/// still missing here refuses the launch.
/// </summary>
public sealed class StreamLaunchContributor : ILaunchContributor
{
    public const string BranchVariable = "THESEUS_BRANCH";

    public const string TicketVariable = "THESEUS_TICKET";

    private readonly StreamSetup _setup;
    private readonly StreamBook _book;

    public StreamLaunchContributor(StreamSetup setup, StreamBook book)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(book);

        _setup = setup;
        _book = book;
    }

    /// <exception cref="InvalidOperationException">The card's worktrees are not ready, or one is on another branch.</exception>
    public void Contribute(LaunchDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (_setup is StreamSetup.Inert)
        {
            return;
        }

        if (!_book.Loaded)
        {
            throw new InvalidOperationException("The board is still reading which cards have worktrees. Start the card again in a moment.");
        }

        if (_book.Stream(draft.CardKey) is not { Repos.Count: > 0 } stream)
        {
            return;
        }

        if (_setup is StreamSetup.Invalid invalid)
        {
            throw new InvalidOperationException($"{invalid.Problem} {draft.CardKey} has worktrees, so it was not started.");
        }

        List<StreamRepo> missing = [];

        foreach (StreamRepo repo in stream.Repos)
        {
            WorktreeState? state = _book.State(repo.Worktree);

            if (state is not { Exists: true })
            {
                missing.Add(repo);
            }
            else if (state.Branch != stream.Branch && (state.Branch is not null || state.IsKnown))
            {
                throw new InvalidOperationException(
                    $"The worktree {repo.Worktree} is on {state.Branch ?? "a detached head"}, not on the card's branch {stream.Branch}. It was left as it is: switch it back before starting the card.");
            }
            else if (state.Branch is null)
            {
                missing.Add(repo);
            }
        }

        if (missing.Count > 0)
        {
            string? problem = _book.Problem(draft.CardKey);

            throw new InvalidOperationException(
                $"The worktrees of {string.Join(", ", missing.Select(repo => repo.Name))} on {stream.Branch} are not made, so {draft.CardKey} was not started."
                + (problem is null ? string.Empty : $" The last attempt said: {problem}"));
        }

        if (stream.WorkingDirectory is { } workingDirectory)
        {
            if (!stream.Lists(workingDirectory))
            {
                throw new InvalidOperationException(
                    $"{draft.CardKey}'s sessions start in {workingDirectory}, which is no longer one of its worktrees. Tick its repository in the Stream section again so it is made.");
            }

            draft.WorkingDirectory = workingDirectory;
        }

        foreach (StreamRepo repo in stream.Repos)
        {
            if (!StreamPaths.Same(repo.Worktree, draft.WorkingDirectory) && !draft.AddDirectories.Any(added => StreamPaths.Same(added, repo.Worktree)))
            {
                draft.AddDirectories.Add(repo.Worktree);
            }
        }

        draft.Environment[BranchVariable] = stream.Branch;

        if (draft.Workstream.JiraKeys is [{ } ticket, ..])
        {
            draft.Environment[TicketVariable] = ticket;
        }

        draft.OpeningFacts.Add(OpeningFact(stream));
    }

    public static string OpeningFact(CardStream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        return $"Branch: {stream.Branch}. Worktrees: {string.Join("; ", stream.Repos.Select(repo => $"{repo.Name} at {repo.Worktree}"))}.";
    }
}
