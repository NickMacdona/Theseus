using System.Text.Json.Nodes;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Lineage;
using Theseus.Core.Mailbox;
using Theseus.Core.Transcripts;

namespace Theseus.Tests.Lineage;

/// <summary>The lineage feature's core over a temp folder: real card files and a real mailbox, a clock the test moves.</summary>
internal sealed class LineageBed : IDisposable
{
    public const string ParentKey = "parent-card";
    public const string ParentSession = "aaaaaaaa-1111-4222-8333-444455556666";

    public LineageBed()
    {
        Root = Path.Combine(Path.GetTempPath(), $"theseus-lineage-{Guid.NewGuid():N}");
        CardsRoot = Path.Combine(Root, "cards");
        Directory.CreateDirectory(CardsRoot);
        Kinds = new MessageKinds();

        foreach (MessageKindInfo kind in LineageText.Kinds)
        {
            Kinds.Register(kind);
        }

        Mailbox = new FileSessionMailbox(Path.Combine(Root, "mailbox"), Kinds);
        Store = new LineageStore(new CardDataStore(CardsRoot), CardsRoot);
        Book = new LineageBook();
    }

    public string Root { get; }

    public string CardsRoot { get; }

    public DateTimeOffset Now { get; set; } = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    public MessageKinds Kinds { get; }

    public FileSessionMailbox Mailbox { get; }

    public LineageStore Store { get; }

    public LineageBook Book { get; }

    public LineageSettings Settings { get; set; } = new();

    public Func<Workstream, string?> Handover { get; set; } = _ => null;

    public LineageService Service => NewService(Book);

    /// <summary>A service over the same files and mailbox; with a new book it knows nothing in memory, as after a restart.</summary>
    public LineageService NewService(LineageBook book) =>
        new(Store, book, Mailbox, Kinds, Settings, () => Now, card => Handover(card));

    public LineageObserver Observer(Func<string, string?>? cardForSession = null) =>
        new(Store, Book, cardForSession ?? (_ => null));

    public static Workstream Card(string key, string title, string? sessionId = null, bool archived = false) =>
        new(key, title, "#208DD7", false, @"C:\work\repo", [@"C:\work\shared"], "Carry on.", 0, "Doing", false, false, archived,
            sessionId, [], null, DateTimeOffset.UnixEpoch)
        {
            Area = "Work",
        };

    /// <summary>Records a card as a fork of another, the way a split leaves it once its session has started.</summary>
    public async Task<ForkOrigin> ForkAsync(string parentKey, string parentTitle, string childKey, string childTitle, DateTimeOffset forkedUtc,
        int parentTurnsAtFork = 0, ForkState state = ForkState.Started)
    {
        ForkOrigin origin = new(parentKey, parentTitle, ParentSession, null, null, forkedUtc, parentTurnsAtFork, null,
            "Own the sample work.", childTitle)
        {
            State = state,
        };

        Book.Put(childKey, await Store.UpdateAsync(childKey, lineage => lineage with { Title = childTitle, Origin = origin }, CancellationToken.None));
        Book.Put(parentKey, await Store.UpdateAsync(parentKey, lineage => lineage with
        {
            Title = parentTitle,
            Children = [.. lineage.Children, new ForkChild(childKey, childTitle, forkedUtc)],
        }, CancellationToken.None));

        return origin;
    }

    public async Task<Checkpoint> CheckpointAsync(string cardKey, string id, string name, DateTimeOffset atUtc, int turns = 0,
        CheckpointKind kind = CheckpointKind.Owner, string? summaryPath = null)
    {
        Checkpoint checkpoint = new(id, name, kind, atUtc, ParentSession, null, null, turns, null) { SummaryPath = summaryPath };

        Book.Put(cardKey, await Store.UpdateAsync(cardKey, lineage => lineage with { Checkpoints = [.. lineage.Checkpoints, checkpoint] },
            CancellationToken.None));

        return checkpoint;
    }

    public IReadOnlyList<SessionMessage> Pending(string cardKey) =>
        [.. Mailbox.Pending(cardKey).Where(message => message.Kind == LineageText.SinceForkKind)];

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

/// <summary>Synthetic transcript lines in the shapes Claude Code writes.</summary>
internal static class Lines
{
    public static readonly DateTimeOffset Start = new(2030, 1, 2, 8, 0, 0, TimeSpan.Zero);

    public static TranscriptLine Prompt(long offset, string text = "Carry on.", DateTimeOffset? at = null) =>
        Parse(offset, at, "user", line => line["message"] = new JsonObject { ["role"] = "user", ["content"] = text });

    public static TranscriptLine Meta(long offset) =>
        Parse(offset, null, "user", line =>
        {
            line["message"] = new JsonObject { ["role"] = "user", ["content"] = "[Request interrupted by user]" };
            line["isMeta"] = true;
        });

    public static TranscriptLine ToolResult(long offset) =>
        Parse(offset, null, "user", line => line["message"] = new JsonObject
        {
            ["role"] = "user",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = "toolu_1", ["content"] = "ok" }),
        });

    public static TranscriptLine Assistant(long offset, JsonObject? usage) =>
        Parse(offset, null, "assistant", line =>
        {
            JsonObject message = new()
            {
                ["role"] = "assistant",
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "Done." }),
            };

            if (usage is not null)
            {
                message["usage"] = usage;
            }

            line["message"] = message;
        });

    public static TranscriptLine Boundary(long offset, string uuid, string trigger = "manual", long pre = 150_000, long post = 9_000,
        DateTimeOffset? at = null) =>
        Parse(offset, at, "system", line =>
        {
            line["subtype"] = "compact_boundary";
            line["uuid"] = uuid;
            line["compactMetadata"] = new JsonObject { ["trigger"] = trigger, ["preTokens"] = pre, ["postTokens"] = post };
        });

    public static TranscriptLine Summary(long offset, string text, DateTimeOffset? at = null) =>
        Parse(offset, at, "user", line =>
        {
            line["message"] = new JsonObject { ["role"] = "user", ["content"] = text };
            line["isCompactSummary"] = true;
        });

    private static TranscriptLine Parse(long offset, DateTimeOffset? at, string type, Action<JsonObject> fill)
    {
        JsonObject line = new()
        {
            ["type"] = type,
            ["isSidechain"] = false,
            ["sessionId"] = LineageBed.ParentSession,
            ["uuid"] = Guid.NewGuid().ToString("D"),
            ["timestamp"] = (at ?? Start.AddSeconds(offset)).ToString("O"),
        };

        fill(line);

        return TranscriptLine.TryParse(line.ToJsonString(), offset)!;
    }
}
