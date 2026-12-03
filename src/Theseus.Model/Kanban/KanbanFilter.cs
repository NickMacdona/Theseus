using Theseus.Model.Projects;
using Theseus.Model.Settings;

namespace Theseus.Model.Kanban;

/// <summary>
/// Which cards the projects kanban shows: every card, only those a session is working on now, only some kinds, or
/// running cards of some kinds. No kind chosen means every kind. Kept with the kanban's folds in
/// <see cref="TheseusSettings.ViewFolds"/>, under a key of its own.
/// </summary>
/// <param name="RunningOnly">Whether only running cards show.</param>
/// <param name="Kinds">The kinds shown; empty for every kind.</param>
public sealed record KanbanFilter(bool RunningOnly, IReadOnlySet<PieceKind> Kinds)
{
    /// <summary>Its key in <see cref="TheseusSettings.ViewFolds"/>.</summary>
    public const string ViewFoldsKey = "kanban:filter";

    private const string RunningWord = "running";

    /// <summary>Every card.</summary>
    public static KanbanFilter All { get; } = new(false, new HashSet<PieceKind>());

    /// <summary>Whether it shows every card.</summary>
    public bool IsAll => !RunningOnly && Kinds.Count == 0;

    /// <summary>Whether a card of this kind, running or not, shows.</summary>
    public bool Shows(PieceKind kind, bool running) => (!RunningOnly || running) && ShowsKind(kind);

    /// <summary>How many of the cards are of this kind and pass Running only: the kind's button's count.</summary>
    public int CountOf(PieceKind kind, IEnumerable<(PieceKind Kind, bool Running)> cards) =>
        cards.Count(card => card.Kind == kind && (!RunningOnly || card.Running));

    /// <summary>How many of the cards are running and of a kind shown: Running only's count.</summary>
    public int RunningCount(IEnumerable<(PieceKind Kind, bool Running)> cards) => cards.Count(card => card.Running && ShowsKind(card.Kind));

    /// <summary>With Running only on or off.</summary>
    public KanbanFilter WithRunningOnly(bool on) => this with { RunningOnly = on };

    /// <summary>With one kind chosen or not.</summary>
    public KanbanFilter WithKind(PieceKind kind, bool on)
    {
        HashSet<PieceKind> kinds = new HashSet<PieceKind>(Kinds);

        if (on)
        {
            kinds.Add(kind);
        }
        else
        {
            kinds.Remove(kind);
        }

        return this with { Kinds = kinds };
    }

    /// <summary>The filter as last left; every card when never set. A kind no longer known is dropped.</summary>
    public static KanbanFilter From(TheseusSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (!settings.ViewFolds.TryGetValue(ViewFoldsKey, out IReadOnlyList<string>? words))
        {
            return All;
        }

        return new KanbanFilter(words.Contains(RunningWord, StringComparer.Ordinal),
            words.Select(word => Enum.TryParse<PieceKind>(word, out PieceKind kind) ? (PieceKind?)kind : null).OfType<PieceKind>().ToHashSet());
    }

    /// <summary>The settings with this filter written into them, and nothing else changed.</summary>
    public TheseusSettings Into(TheseusSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IEnumerable<string> running = RunningOnly ? [RunningWord] : [];

        return settings with
        {
            ViewFolds = new Dictionary<string, IReadOnlyList<string>>(settings.ViewFolds)
            {
                [ViewFoldsKey] = [.. running.Concat(Kinds.Order().Select(kind => kind.ToString()))],
            },
        };
    }

    private bool ShowsKind(PieceKind kind) => Kinds.Count == 0 || Kinds.Contains(kind);
}
