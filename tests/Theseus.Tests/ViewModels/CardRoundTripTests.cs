using System.Reflection;
using Theseus.App.ViewModels;
using Theseus.Model.Breakers;
using Theseus.Model.Domain;
using Theseus.Model.Running;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A card is stored in two shapes, its plan file and its entry in the board file, and mapped between them by hand in
/// several places. These tests set every property to a value that is not its default, save the card the way the board
/// does, read it back the way the board does, and name each property that did not come back. A property added to
/// either shape without being carried both ways fails here.
/// </summary>
public sealed class CardRoundTripTests
{
    private const string Key = "full-card";
    private const string WrittenAt = "2026-11-30T09:15:00";

    private static readonly DateTimeOffset At = new(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);

    /// <summary>Worked out on each read from the projects or the start being made, and never stored.</summary>
    private static readonly string[] NeverStored = [nameof(Workstream.Project), nameof(Workstream.Slug), nameof(Workstream.StartInstruction)];

    /// <summary>
    /// What saving a card loses today: the board keeps whatever its file held for whether the colour was chosen by hand,
    /// and nothing sets it from the card. Known, and kept here so the list can only shrink.
    /// </summary>
    private static readonly string[] KnownLossOnSave = [nameof(Workstream.ColorIsManual)];

    /// <summary>
    /// What saving a card with no board entry writes wrongly today: a fresh entry is always written as not archived and
    /// as a colour chosen by hand, and as created now. Known, and kept here so the list can only shrink.
    /// </summary>
    private static readonly string[] KnownLossOnFreshEntry =
        [nameof(WorkstreamSidecar.ColorIsManual), nameof(WorkstreamSidecar.CreatedUtc), nameof(WorkstreamSidecar.IsArchived)];

    /// <summary>
    /// What archiving a card the board has never saved loses today: it writes a new board entry from a short list of
    /// fields. Known, and kept here so the list can only shrink; when one mapper carries every field it is empty.
    /// </summary>
    private static readonly string[] KnownLossOnFirstArchive =
    [
        nameof(Workstream.Area),
        nameof(Workstream.BreakerResetUtc),
        nameof(Workstream.Breaker),
        nameof(Workstream.EveryStartPrompt),
        nameof(Workstream.IsPaused),
        nameof(Workstream.PauseReason),
        nameof(Workstream.PausedBy),
        nameof(Workstream.PausedUtc),
        nameof(Workstream.RemovedJiraKeys),
        nameof(Workstream.Role),
        nameof(Workstream.RunMode),
        nameof(Workstream.WindowGroup),
    ];

    [Test]
    public void TheFullCard_SetsEveryProperty_AwayFromItsDefault()
    {
        Workstream full = Full();
        IEnumerable<string> unset = Properties<Workstream>()
            .Where(property => property.Name != nameof(Workstream.ReopenTomorrow) && IsDefault(property.GetValue(full)))
            .Select(property => property.Name);

        Assert.Multiple(() =>
        {
            Assert.That(unset, Is.Empty, "Give each new property a value in Full(), so the round trip can see it carried");
            Assert.That(full.ReopenTomorrow, Is.False, "a card with no board entry reads as true");
        });
    }

    [Test]
    public void ACardTheBoardHasSaved_ReadsBackWithEveryStoredProperty_ThroughAPauseAndAnArchive_ButWhatIsKnown()
    {
        BoardFixture fixture = new BoardFixture().With(Key);
        WorkstreamCardViewModel card = SaveThenArchive(fixture);

        Assert.That(Lost(ReadBack(fixture)), Is.EquivalentTo(KnownLossOnSave),
            "Saved and archived: a property that now survives comes off the known list; one newly lost is a bug");
        Assert.That(card.Key, Is.EqualTo(Key));
    }

    [Test]
    public void ACardArchivedBeforeTheBoardSavedIt_LosesOnlyWhatIsKnown()
    {
        BoardFixture fixture = new BoardFixture().Plan(Key, PlanOf(Full()));

        fixture.Board.Refresh();
        WorkstreamCardViewModel card = fixture.Card(Key)!;

        card.Workstream = Full() with { IsArchived = false };
        fixture.Board.SetArchived(card, archived: true);

        Assert.That(Lost(ReadBack(fixture)), Is.EquivalentTo(KnownLossOnFirstArchive),
            "Archiving a card with no board entry yet: a property that now survives comes off the known list; one newly lost is a bug");
    }

    [Test]
    public void EveryBoardFileProperty_IsWrittenBackUnchanged_WhenTheEntryIsUpdated()
    {
        WorkstreamSidecar stored = FullSidecar();
        BoardFixture fixture = Shown(new BoardFixture().With(Key).Sidecar(Key, _ => stored).Plan(Key, PlanOf(Full())));

        fixture.Board.Refresh();
        fixture.Board.Persist(fixture.Card(Key)!);

        WorkstreamSidecar written = fixture.Sidecars.Single();
        IEnumerable<string> unset = Properties<WorkstreamSidecar>()
            .Where(property => property.Name != nameof(WorkstreamSidecar.ReopenTomorrow) && IsDefault(property.GetValue(stored)))
            .Select(property => property.Name);
        IEnumerable<string> changed = Properties<WorkstreamSidecar>()
            .Where(property => property.Name != nameof(WorkstreamSidecar.UpdatedUtc)
                               && !Same(property.GetValue(stored), property.GetValue(written)))
            .Select(property => property.Name);

        Assert.Multiple(() =>
        {
            Assert.That(unset, Is.Empty, "Give each new board-file property a value in FullSidecar()");
            Assert.That(changed, Is.Empty, "Board-file properties changed by saving the card over its entry");
        });
    }

    [Test]
    public void EveryBoardFileProperty_IsReadIntoTheCard_AndWrittenToAFreshEntry_ButWhatIsKnown()
    {
        WorkstreamSidecar stored = FullSidecar() with { ColorIsManual = false };
        BoardFixture fixture = Shown(new BoardFixture().With(Key).Sidecar(Key, _ => stored).Plan(Key, PlanOf(Full())));

        fixture.Board.Refresh();
        WorkstreamCardViewModel card = fixture.Card(Key)!;

        fixture.Forget(Key);
        fixture.Board.Persist(card);

        WorkstreamSidecar written = fixture.Sidecars.Single();
        IEnumerable<string> changed = Properties<WorkstreamSidecar>()
            .Where(property => property.Name != nameof(WorkstreamSidecar.UpdatedUtc)
                               && !Same(property.GetValue(stored), property.GetValue(written)))
            .Select(property => property.Name);

        Assert.That(changed, Is.EquivalentTo(KnownLossOnFreshEntry),
            "Every board-file property must reach the card and come back from it; one that now does comes off the known list");
    }

    private static WorkstreamCardViewModel SaveThenArchive(BoardFixture fixture)
    {
        fixture.Plan(Key, PlanOf(Full()));
        fixture.Board.Refresh();

        WorkstreamCardViewModel card = fixture.Card(Key)!;

        card.Workstream = Full() with { IsArchived = false };
        fixture.Board.Persist(card);
        fixture.Board.SetArchived(card, archived: true);

        return card;
    }

    /// <summary>Shows only the archived cards, as the board does with its archive open, for a card stored archived.</summary>
    private static BoardFixture Shown(BoardFixture fixture)
    {
        fixture.Board.ShowArchived = true;

        return fixture;
    }

    private static Workstream ReadBack(BoardFixture fixture)
    {
        Dictionary<string, SessionPlan> plans = fixture.Plans.Keys()
            .ToDictionary(key => key, key => fixture.Plans.TryRead(key)!, StringComparer.OrdinalIgnoreCase);

        return WorkstreamAssembler.Assemble(plans, fixture.Sidecars).Single();
    }

    private static IReadOnlyList<string> Lost(Workstream read)
    {
        Workstream full = Full();

        return
        [
            .. Properties<Workstream>()
                .Where(property => !NeverStored.Contains(property.Name) && !Same(property.GetValue(full), property.GetValue(read)))
                .Select(property => property.Name)
                .Order(StringComparer.Ordinal),
        ];
    }

    private static Workstream Full() =>
        new(Key, "Every field", "#123456", ColorIsManual: true, @"C:\work\full", [@"C:\work\extra"], "Carry on.", BoardOrder: 7,
            Column: "In progress", IsBlocked: true, ReopenTomorrow: false, IsArchived: true, LastSessionId: "session-1",
            JiraKeys: ["ABC-1"], StatusDocumentPath: @"C:\notes\full.md", WorkstreamAssembler.ParseWrittenAt(WrittenAt))
        {
            Area = "Dev",
            IsPaused = true,
            PausedBy = "lead-card",
            PauseReason = "Waiting on a review.",
            PausedUtc = At,
            RemovedJiraKeys = ["ABC-2"],
            WindowGroup = "Second",
            EveryStartPrompt = "Read the brief.",
            Role = WorkstreamRole.Verifier,
            Tags = ["urgent"],
            RunMode = RunMode.Headless,
            Breaker = new BreakerTrip(BreakerKind.NoProgress, "Three runs without progress.", At),
            BreakerResetUtc = At.AddHours(1),
            Project = "theseus",
            Slug = "full",
            StartInstruction = "Restart.",
        };

    private static SessionPlan PlanOf(Workstream workstream) =>
        new(workstream.BoardOrder, workstream.Title, workstream.ColorHex, workstream.WorkingDirectory, workstream.AddDirectories,
            ResumeSessionId: null, WrittenAt, workstream.Prompt);

    private static WorkstreamSidecar FullSidecar()
    {
        Workstream full = Full();

        return new WorkstreamSidecar(Key, full.Column, full.IsBlocked, full.IsArchived, full.ColorIsManual, full.ReopenTomorrow, full.JiraKeys,
            full.StatusDocumentPath, full.LastSessionId, At.AddDays(-1), At)
        {
            RemovedJiraKeys = full.RemovedJiraKeys,
            IsPaused = full.IsPaused,
            PausedBy = full.PausedBy,
            PauseReason = full.PauseReason,
            PausedUtc = full.PausedUtc,
            Area = full.Area,
            WindowGroup = full.WindowGroup,
            EveryStartPrompt = full.EveryStartPrompt,
            Role = full.Role,
            Tags = full.Tags,
            RunMode = full.RunMode,
            Breaker = full.Breaker,
            BreakerResetUtc = full.BreakerResetUtc,
        };
    }

    private static IEnumerable<PropertyInfo> Properties<T>() =>
        typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.Name != "EqualityContract");

    private static bool IsDefault(object? value) =>
        value is null
        || (value is System.Collections.IEnumerable items and not string && !items.GetEnumerator().MoveNext())
        || (value.GetType().IsValueType && value.Equals(Activator.CreateInstance(value.GetType())));

    private static bool Same(object? expected, object? actual) =>
        expected is System.Collections.IEnumerable left and not string && actual is System.Collections.IEnumerable right
            ? left.Cast<object?>().SequenceEqual(right.Cast<object?>())
            : Equals(expected, actual);
}
