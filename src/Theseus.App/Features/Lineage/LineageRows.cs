using System.Windows;
using Theseus.App.ViewModels;
using Theseus.Core.Domain;
using Theseus.Core.Lineage;
using Theseus.Core.Notes;
using Theseus.Core.Sessions;

namespace Theseus.App.Features.Lineage;

/// <summary>A chip on a card: what it was forked from, or how many forks it has. A record, so an unchanged one leaves the card untouched.</summary>
public sealed record LineageBadge(string Text, string Detail, bool IsProblem)
{
    public const int TitleLength = 28;

    public static LineageBadge ForkOf(ForkOrigin origin, string parentTitle)
    {
        ArgumentNullException.ThrowIfNull(origin);

        string parent = LineageText.Short(parentTitle, TitleLength);

        return origin.State switch
        {
            ForkState.Failed => new LineageBadge("fork failed", origin.Detail ?? $"The fork of {parent} did not start.", true),
            ForkState.Mismatch => new LineageBadge($"fork of {parent}", origin.Detail ?? "The session id does not match the one chosen.", true),
            ForkState.Unconfirmed => new LineageBadge($"fork of {parent}", origin.Detail ?? "No session start was seen.", true),
            _ => new LineageBadge($"fork of {parent}", $"Forked from \"{parentTitle}\" at {LineageText.Time(origin.ForkedUtc)}. Role: {origin.Role}", false),
        };
    }

    public static LineageBadge Forks(int count) =>
        new(count == 1 ? "1 fork" : $"{count} forks", "Cards forked from this card's session. See the Lineage panel.", false);
}

/// <summary>One card in the panel's tree. A record over a record, so an unchanged node is not redrawn.</summary>
public sealed record LineageNodeRow(LineageNode Node)
{
    private const double IndentPerLevel = 14;

    public Thickness Indent => new(Node.Depth * IndentPerLevel, 0, 0, 0);

    public string Key => Node.Key;

    public string Title => Node.Title;

    public string State => Node.State;

    public bool IsGone => Node.IsGone;

    public string Context => Node.Context;

    public bool HasContext => Node.Context.Length > 0;

    public string Fork => Node.Fork;

    public bool IsFork => Node.Fork.Length > 0;

    public string Problem => Node.Problem ?? string.Empty;

    public bool HasProblem => Node.Problem is { Length: > 0 };
}

public sealed record CheckpointRow(string Id, string Name, string Detail, string SummaryPath, bool CanTell)
{
    public bool HasSummary => SummaryPath.Length > 0;

    public static CheckpointRow From(Checkpoint checkpoint, long? contextWindowTokens, bool canTell)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);

        List<string> facts =
        [
            LineageText.Time(checkpoint.AtUtc),
            checkpoint.Kind == CheckpointKind.Compaction ? "compaction" : "recorded by you",
            LineageText.Turns(checkpoint.Turns),
        ];

        if (checkpoint is { PreTokens: { } before, PostTokens: { } after })
        {
            facts.Add($"{TokenCount.Format(before)} to {TokenCount.Format(after)} tokens");
        }
        else if (LineageText.Context(checkpoint.ContextTokens, contextWindowTokens) is { Length: > 0 } context)
        {
            facts.Add(context);
        }

        return new CheckpointRow(checkpoint.Id, checkpoint.Name, string.Join(", ", facts), checkpoint.SummaryPath ?? string.Empty, canTell);
    }
}

/// <summary>The card's parent or one of its forks, in the drawer.</summary>
public sealed record RelationRow(string Key, string Title, string Detail, bool IsGone);

/// <summary>Everything the drawer's Lineage section shows for one card, gathered off the UI thread.</summary>
public sealed record LineageDrawerData(
    string Summary,
    bool HasSession,
    IReadOnlyList<object> Parent,
    IReadOnlyList<object> Children,
    IReadOnlyList<object> Checkpoints)
{
    public static LineageDrawerData Empty { get; } = new(string.Empty, false, [], [], []);

    public static LineageDrawerData From(string cardKey, LineageBook book, IReadOnlyList<LiveSession> live, long? contextWindowTokens)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(live);

        Workstream? card = book.Card(cardKey);
        CardLineage lineage = book.Lineage(cardKey);
        SessionGauge? gauge = book.Gauge(card?.LastSessionId);
        Dictionary<string, Workstream> onBoard = new(StringComparer.OrdinalIgnoreCase);

        foreach (Workstream known in book.Cards.Where(known => !known.IsArchived))
        {
            onBoard.TryAdd(known.Key, known);
        }

        string State(string key) =>
            onBoard.TryGetValue(key, out Workstream? found) ? NoteCard.Describe(NoteCard.From(found, live).Session) : LineageTree.Gone;

        List<string> summary = [];

        if (gauge is not null)
        {
            if (LineageText.Context(gauge.ContextTokens, contextWindowTokens) is { Length: > 0 } context)
            {
                summary.Add($"Context: {context}");
            }

            summary.Add($"{LineageText.Turns(gauge.Turns)} seen");
        }

        List<object> parent = [];

        if (lineage.Origin is { } origin)
        {
            string title = onBoard.TryGetValue(origin.ParentKey, out Workstream? found) ? found.Title : origin.ParentTitle;
            List<string> facts =
            [
                $"session {State(origin.ParentKey)}",
                $"forked at {LineageText.Time(origin.ForkedUtc)}",
                LineageTree.ForkFacts(origin, onBoard, book.Gauge),
                $"role: {origin.Role}",
            ];

            if (origin.State is not (ForkState.Started or ForkState.Pending) && origin.Detail is { } detail)
            {
                facts.Add(detail);
            }

            parent.Add(new RelationRow(origin.ParentKey, title, string.Join("; ", facts), !onBoard.ContainsKey(origin.ParentKey)));
        }

        List<object> children = [.. lineage.Children.OrderBy(child => child.ForkedUtc).Select(child =>
        {
            ForkOrigin? made = book.Lineage(child.Key).Origin;
            List<string> facts = [$"session {State(child.Key)}", $"forked at {LineageText.Time(child.ForkedUtc)}"];

            if (made is { State: not (ForkState.Started or ForkState.Pending), Detail: { } detail })
            {
                facts.Add(detail);
            }

            return (object)new RelationRow(child.Key, onBoard.TryGetValue(child.Key, out Workstream? found) ? found.Title : child.Title,
                string.Join("; ", facts), !onBoard.ContainsKey(child.Key));
        })];

        List<object> checkpoints = [.. lineage.Checkpoints
            .OrderByDescending(checkpoint => checkpoint.AtUtc)
            .Select(checkpoint => (object)CheckpointRow.From(checkpoint, contextWindowTokens, lineage.Children.Count > 0))];

        return new LineageDrawerData(string.Join(", ", summary), !string.IsNullOrWhiteSpace(card?.LastSessionId), parent, children, checkpoints);
    }
}

/// <summary>One child on the split form.</summary>
public sealed class SplitRowViewModel : ObservableObject
{
    private string _title = string.Empty;
    private string _role = string.Empty;

    public string Title
    {
        get => _title;
        set => Set(ref _title, value);
    }

    /// <summary>The owner's own words for what this fork is for. It is sent as typed.</summary>
    public string Role
    {
        get => _role;
        set => Set(ref _role, value);
    }
}
