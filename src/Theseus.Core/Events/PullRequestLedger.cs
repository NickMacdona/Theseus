namespace Theseus.Core.Events;

/// <param name="Changed">False when the state said nothing the ledger did not already hold.</param>
/// <param name="Previous">What the ledger held before, or null for a pull request never seen.</param>
public sealed record LedgerChange(
    bool Changed,
    PullRequestRecord Record,
    PullRequestRecord? Previous,
    IReadOnlyList<PullRequestFact> Facts);

/// <summary>
/// The last known state of every pull request, by repo and id, and the single place facts are
/// derived: each state an event source repeats is compared with the one held, and a fact comes out
/// once, when something became true, never once per poll. Not thread-safe: <see cref="PullRequestFeed"/>
/// takes turns on it.
/// </summary>
public sealed class PullRequestLedger
{
    /// <summary>How many polls in a row must show a pass against another commit before it is called stale.</summary>
    public const int StaleConfirmations = 2;

    private readonly Dictionary<string, PullRequestRecord> _records = new(StringComparer.Ordinal);

    public PullRequestLedger()
    {
    }

    public PullRequestLedger(IEnumerable<PullRequestRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);

        foreach (PullRequestRecord record in records)
        {
            _records[record.Key] = record;
        }
    }

    public IReadOnlyList<PullRequestRecord> Records =>
    [
        .. _records.Values
            .OrderBy(record => record.State.Repo, StringComparer.OrdinalIgnoreCase)
            .ThenBy(record => record.State.PullRequest.Id),
    ];

    public PullRequestRecord? Find(string repo, int id) =>
        _records.TryGetValue(PullRequestRecord.KeyFor(repo, id), out PullRequestRecord? record) ? record : null;

    public PullRequestRecord? FindByUrl(string url) => _records.Values.FirstOrDefault(record => record.IsAt(url));

    public LedgerChange Apply(PullRequestState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        string key = PullRequestRecord.KeyFor(state.Repo, state.PullRequest.Id);
        ChecksReading reading = ChecksReading.Of(state);
        LedgerChange change = _records.TryGetValue(key, out PullRequestRecord? previous)
            ? Compare(previous, state, reading)
            : Baseline(state, reading);

        if (change.Changed)
        {
            _records[key] = change.Record;
        }

        return change;
    }

    /// <summary>Puts back what was held before a change, so the same state derives the same facts again.</summary>
    public void Restore(LedgerChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (!change.Changed)
        {
            return;
        }

        if (change.Previous is null)
        {
            _records.Remove(change.Record.Key);
        }
        else
        {
            _records[change.Previous.Key] = change.Previous;
        }
    }

    /// <summary>Drops merged and abandoned pull requests that have not changed since <paramref name="before"/>.</summary>
    public int Forget(DateTimeOffset before)
    {
        List<string> old =
        [
            .. _records
                .Where(pair => pair.Value.State.Status != PullRequestStatus.Active && pair.Value.LastChangedUtc < before)
                .Select(pair => pair.Key),
        ];

        foreach (string key in old)
        {
            _records.Remove(key);
        }

        return old.Count;
    }

    // Old news is not announced for a pull request met for the first time: that it merged, that its
    // target moved or that it is green was true before anyone was watching. A failure, a stale
    // green or a conflict is different: it is still wrong now, so whoever starts watching is told.
    private static LedgerChange Baseline(PullRequestState state, ChecksReading reading)
    {
        ChecksVerdict verdict = reading.NeedsConfirming ? ChecksVerdict.None : reading.Verdict;
        Dictionary<string, DateTimeOffset> checkTimes = new(StringComparer.Ordinal);

        foreach (PullRequestCheck check in state.Checks)
        {
            checkTimes[check.Id] = state.AtUtc;
        }

        PullRequestRecord record = new(
            state,
            [PullRequestUrl.Normalise(state.PullRequest.Url)],
            verdict,
            reading.NeedsConfirming ? 1 : 0,
            TargetMovedSinceChecks: false,
            FirstSeenUtc: state.AtUtc,
            StatusChangedUtc: state.AtUtc,
            HeadChangedUtc: null,
            TargetChangedUtc: null,
            ChecksChangedUtc: null,
            checkTimes,
            state.MergeStatus);

        List<PullRequestFact> facts = [];

        if (state.Status == PullRequestStatus.Active && FactFor(verdict) is { } kind && kind != PullRequestFactKind.ChecksPassed)
        {
            facts.Add(new PullRequestFact(kind, record, AtBaseline: true));
        }

        if (record.HasConflicts)
        {
            facts.Add(new PullRequestFact(PullRequestFactKind.HasConflicts, record, AtBaseline: true));
        }

        return new LedgerChange(true, record, null, facts);
    }

    private static LedgerChange Compare(PullRequestRecord previous, PullRequestState state, ChecksReading reading)
    {
        PullRequestState before = previous.State;
        bool knownUrl = previous.IsAt(state.PullRequest.Url);
        bool confirming = reading.NeedsConfirming && previous.Verdict != ChecksVerdict.Stale;

        if (before.SaysTheSameAs(state) && knownUrl && !confirming)
        {
            return new LedgerChange(false, previous, previous, []);
        }

        DateTimeOffset at = state.AtUtc;
        bool active = state.Status == PullRequestStatus.Active;
        bool statusChanged = before.Status != state.Status;
        bool headMoved = !Commits.Same(before.HeadCommit, state.HeadCommit);
        bool targetChanged = !Commits.Same(before.TargetHeadCommit, state.TargetHeadCommit);
        bool targetMoved = active
                           && before.Status == PullRequestStatus.Active
                           && targetChanged
                           && before.TargetHeadCommit.Length > 0
                           && state.TargetHeadCommit.Length > 0;
        bool buildsChanged = !before.BuildChecks.SequenceEqual(state.BuildChecks);

        // A new head is a new thing to validate, so whatever was said about the old one no longer counts as said.
        bool startAfresh = headMoved || statusChanged;
        ChecksVerdict verdictBefore = startAfresh ? ChecksVerdict.None : previous.Verdict;
        ChecksVerdict verdict = reading.Verdict;
        int sightings = 0;

        if (reading.NeedsConfirming && verdictBefore != ChecksVerdict.Stale)
        {
            sightings = (startAfresh ? 0 : previous.StaleSightings) + 1;
            verdict = sightings >= StaleConfirmations ? ChecksVerdict.Stale : verdictBefore;
        }

        bool targetMovedSinceChecks = active && !headMoved && !buildsChanged
                                      && ((targetMoved && ChecksReading.HasResults(state)) || previous.TargetMovedSinceChecks);

        PullRequestMergeStatus mergeStatus = state.MergeStatus == PullRequestMergeStatus.Unknown
            ? previous.MergeStatus
            : state.MergeStatus;

        Dictionary<string, PullRequestCheck> checksBefore = new(StringComparer.Ordinal);

        foreach (PullRequestCheck check in before.Checks)
        {
            checksBefore[check.Id] = check;
        }

        Dictionary<string, DateTimeOffset> checkTimes = new(StringComparer.Ordinal);

        foreach (PullRequestCheck check in state.Checks)
        {
            checkTimes[check.Id] =
                checksBefore.TryGetValue(check.Id, out PullRequestCheck? was)
                && was == check
                && previous.CheckChangedUtc.TryGetValue(check.Id, out DateTimeOffset since)
                    ? since
                    : at;
        }

        PullRequestRecord record = new(
            state,
            knownUrl ? previous.Urls : [.. previous.Urls, PullRequestUrl.Normalise(state.PullRequest.Url)],
            verdict,
            sightings,
            targetMovedSinceChecks,
            previous.FirstSeenUtc,
            statusChanged ? at : previous.StatusChangedUtc,
            headMoved ? at : previous.HeadChangedUtc,
            targetChanged ? at : previous.TargetChangedUtc,
            verdict != previous.Verdict ? at : previous.ChecksChangedUtc,
            checkTimes,
            mergeStatus);

        List<PullRequestFact> facts = [];

        if (statusChanged && state.Status == PullRequestStatus.Merged)
        {
            facts.Add(new PullRequestFact(PullRequestFactKind.Merged, record, AtBaseline: false));
        }

        if (statusChanged && state.Status == PullRequestStatus.Abandoned)
        {
            facts.Add(new PullRequestFact(PullRequestFactKind.Abandoned, record, AtBaseline: false));
        }

        if (active && targetMoved)
        {
            facts.Add(new PullRequestFact(PullRequestFactKind.TargetMoved, record, AtBaseline: false));
        }

        if (active && verdict != verdictBefore && FactFor(verdict) is { } kind)
        {
            facts.Add(new PullRequestFact(kind, record, AtBaseline: false));
        }

        if (active && mergeStatus != previous.MergeStatus)
        {
            if (mergeStatus == PullRequestMergeStatus.Conflicts)
            {
                facts.Add(new PullRequestFact(PullRequestFactKind.HasConflicts, record, AtBaseline: false));
            }
            else if (previous.MergeStatus == PullRequestMergeStatus.Conflicts)
            {
                facts.Add(new PullRequestFact(PullRequestFactKind.ConflictsCleared, record, AtBaseline: false));
            }
        }

        return new LedgerChange(true, record, previous, facts);
    }

    private static PullRequestFactKind? FactFor(ChecksVerdict verdict) => verdict switch
    {
        ChecksVerdict.Passed => PullRequestFactKind.ChecksPassed,
        ChecksVerdict.Failed => PullRequestFactKind.ChecksFailed,
        ChecksVerdict.Stale => PullRequestFactKind.ChecksStale,
        _ => null,
    };
}
