using Theseus.App.ViewModels;
using Theseus.Core.Streams;

namespace Theseus.App.Features.Stream;

/// <summary>A clone the owner may tick for the card, with its worktree's state once made.</summary>
public sealed class StreamRepoRow(string name, bool isChosen, bool canToggle, string state) : ObservableObject
{
    private bool _isChosen = isChosen;

    public string Name { get; } = name;

    public bool IsChosen
    {
        get => _isChosen;
        set => Set(ref _isChosen, value);
    }

    /// <summary>A repository whose worktree exists is unticked only by removing the worktree.</summary>
    public bool CanToggle { get; } = canToggle;

    public string State { get; } = state;
}

/// <summary>One worktree on a removal checklist: tickable only when it is clean and no other card lists it.</summary>
public sealed class RemovalRow(RemovalCandidate candidate, string? owner) : ObservableObject
{
    private bool _isTicked;

    public RemovalCandidate Candidate { get; } = candidate;

    /// <summary>The card the worktree was made for, on the orphaned list.</summary>
    public string? Owner { get; } = owner;

    public string Title => Owner is null ? $"{Candidate.Repo} - {Candidate.Worktree}" : $"{Owner} / {Candidate.Repo} - {Candidate.Worktree}";

    public string State => Candidate.State.Describe();

    public string Reason => Candidate.Reason ?? string.Empty;

    public bool CanRemove => Candidate.CanRemove;

    public bool IsTicked
    {
        get => _isTicked;
        set => Set(ref _isTicked, value && CanRemove);
    }
}
