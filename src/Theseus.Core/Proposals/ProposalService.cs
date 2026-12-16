using System.Text;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Stopping;

namespace Theseus.Core.Proposals;

/// <summary>A proposal with what the board knows of the card it became.</summary>
/// <param name="MadeCardOnBoard">Whether the card an approved proposal became is still on the board.</param>
public sealed record ProposalView(Proposal Proposal, bool MadeCardOnBoard);

/// <summary>What the owner does to a waiting proposal. Each refusal is an outcome, not an exception.</summary>
public interface IProposalOwner
{
    Task<ApprovalOutcome> ApproveAsync(string cardKey, string id, ApprovalChoices choices, CancellationToken cancellationToken);

    Task<ApprovalOutcome> RejectAsync(string cardKey, string id, string? note, CancellationToken cancellationToken);
}

/// <summary>
/// The single route by which proposals are raised, decided and reported on: the store changes, the
/// card log records it, and the proposing card is told through its mailbox. A proposal is marked
/// approved only once its card exists; nothing here starts a session the owner did not approve.
/// </summary>
public sealed class ProposalService : IProposalOwner
{
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly ProposalStore _store;
    private readonly Func<IReadOnlyList<Workstream>> _cards;
    private readonly IProposalHost _host;
    private readonly ICardLog _log;
    private readonly ISessionMailbox _mailbox;
    private readonly MessageKinds _kinds;
    private readonly ISystemClock _clock;
    private readonly CardPaths _paths;
    private readonly Func<Workstream, string> _handover;
    private readonly SemaphoreSlim _decisions = new(1, 1);

    /// <param name="cards">Every card as the board assembles it from disk, archived ones included. Called off the UI thread.</param>
    /// <param name="cardsRoot">Where reports too long for one message are written, under the proposing card's folder.</param>
    /// <param name="handover">Where a card's handover notes are kept. Defaults to <see cref="HandoffPath.For"/>.</param>
    public ProposalService(
        ProposalStore store,
        Func<IReadOnlyList<Workstream>> cards,
        IProposalHost host,
        ICardLog log,
        ISessionMailbox mailbox,
        MessageKinds kinds,
        ISystemClock clock,
        string cardsRoot,
        Func<Workstream, string>? handover = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(mailbox);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(clock);

        _store = store;
        _cards = cards;
        _host = host;
        _log = log;
        _mailbox = mailbox;
        _kinds = kinds;
        _clock = clock;
        _paths = new CardPaths(cardsRoot);
        _handover = handover ?? HandoffPath.For;
    }

    public ProposalStore Store => _store;

    /// <summary>Records a proposal, or changes the waiting one of the same title on the same card.</summary>
    public async Task<ProposalOutcome> ProposeAsync(ProposalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        (Checked? asked, string? refusal) = await Task.Run(() => Check(request), cancellationToken).ConfigureAwait(false);

        if (asked is null)
        {
            return ProposalOutcome.Refused(refusal!);
        }

        if ((await _store.ReadAsync(request.CardKey, cancellationToken).ConfigureAwait(false)).Origin is { Depth: > ProposalText.MaxProposerDepth } origin)
        {
            return ProposalOutcome.Refused(
                $"Card {request.CardKey} was made from a proposal by card {origin.ProposerKey}, which was itself made from a proposal. A card at that depth cannot propose.");
        }

        DateTimeOffset now = _clock.UtcNow;
        Proposal? recorded = null;
        bool updated = false;
        string? full = null;

        await _store.UpdateAsync(request.CardKey, current =>
        {
            List<Proposal> proposals = [.. current.Proposals];
            int same = proposals.FindIndex(known => known.IsWaiting && string.Equals(known.Title, asked.Title, StringComparison.OrdinalIgnoreCase));

            if (same >= 0)
            {
                recorded = proposals[same] with
                {
                    SessionId = request.SessionId,
                    Title = asked.Title,
                    Opening = asked.Opening,
                    Brief = asked.Brief,
                    DoneCriteria = asked.Criteria,
                    Kind = asked.Kind,
                    Issue = asked.Issue,
                    WaitForIt = request.WaitForIt,
                    ReportBack = asked.ReportBack,
                    UpdatedUtc = now,
                };
                proposals[same] = recorded;
                updated = true;

                return current with { Proposals = proposals };
            }

            List<Proposal> waiting = [.. proposals.Where(known => known.IsWaiting)];

            if (waiting.Count >= ProposalText.MaxWaiting)
            {
                full = $"Card {request.CardKey} has {waiting.Count} proposals waiting for the owner ({string.Join(", ", waiting.Select(known => known.Id))}); the most is {ProposalText.MaxWaiting}.";

                return current;
            }

            recorded = new Proposal(NewId(proposals), request.CardKey, request.SessionId, asked.Title, asked.Opening, asked.Brief,
                asked.Criteria, asked.Kind, asked.Issue, request.WaitForIt, asked.ReportBack, now, now, ProposalState.Waiting);
            proposals.Add(recorded);

            return current with { Proposals = proposals };
        }, cancellationToken).ConfigureAwait(false);

        if (recorded is null)
        {
            return ProposalOutcome.Refused(full!);
        }

        await LogAsync(request.CardKey, updated ? ProposalText.LogUpdated : ProposalText.LogProposed,
            $"{(updated ? "Changed proposal" : "Proposed")} \"{recorded.Title}\" ({ProposalText.Describe(recorded.Kind)})", null, recorded.Id,
            cancellationToken).ConfigureAwait(false);

        return new ProposalOutcome(recorded, updated, null);
    }

    /// <summary>A card's proposals, oldest first.</summary>
    public async Task<IReadOnlyList<ProposalView>> ListAsync(string cardKey, CancellationToken cancellationToken)
    {
        CardProposals own = await _store.ReadAsync(cardKey, cancellationToken).ConfigureAwait(false);

        if (own.Proposals.Count == 0)
        {
            return [];
        }

        HashSet<string> onBoard = await Task.Run(
            () => _cards().Select(card => card.Key).ToHashSet(StringComparer.OrdinalIgnoreCase), cancellationToken).ConfigureAwait(false);

        return [.. own.Proposals
            .OrderBy(proposal => proposal.CreatedUtc)
            .Select(proposal => new ProposalView(proposal, proposal.MadeCardKey is { } made && onBoard.Contains(made)))];
    }

    /// <summary>Every card as the board has it on disk now, read off the caller's thread.</summary>
    public Task<IReadOnlyList<Workstream>> CardsAsync(CancellationToken cancellationToken) => Task.Run(_cards, cancellationToken);

    /// <summary>Where a card made from a proposal came from, or null for any other card.</summary>
    public async Task<ProposalOrigin?> OriginAsync(string cardKey, CancellationToken cancellationToken) =>
        (await _store.ReadAsync(cardKey, cancellationToken).ConfigureAwait(false)).Origin;

    /// <summary>The proposing card takes back a waiting proposal. It asked for this, so nothing is sent to it.</summary>
    public async Task<ProposalOutcome> WithdrawAsync(string cardKey, string id, CancellationToken cancellationToken)
    {
        await _decisions.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            (Proposal? withdrawn, string? refusal) = await DecideAsync(cardKey, id,
                proposal => proposal with { State = ProposalState.Withdrawn, DecidedUtc = _clock.UtcNow }, cancellationToken).ConfigureAwait(false);

            if (withdrawn is null)
            {
                return ProposalOutcome.Refused(refusal!);
            }

            await LogAsync(cardKey, ProposalText.LogWithdrawn, $"Withdrew proposal \"{withdrawn.Title}\"", null, withdrawn.Id, cancellationToken)
                .ConfigureAwait(false);

            return new ProposalOutcome(withdrawn, false, null);
        }
        finally
        {
            _decisions.Release();
        }
    }

    public async Task<ApprovalOutcome> RejectAsync(string cardKey, string id, string? note, CancellationToken cancellationToken)
    {
        string? trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

        if (trimmed is { Length: > ProposalText.MaxNoteLength })
        {
            return ApprovalOutcome.Refused($"The note is {trimmed.Length} characters; the most is {ProposalText.MaxNoteLength}.");
        }

        await _decisions.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            (Proposal? waiting, string? notWaiting) = await WaitingAsync(cardKey, id, cancellationToken).ConfigureAwait(false);

            if (waiting is null)
            {
                return ApprovalOutcome.Refused(notWaiting!);
            }

            DateTimeOffset now = _clock.UtcNow;
            SessionMessage message = await TellAsync(waiting, ProposalText.RejectedKind, ProposalText.Rejected(waiting, trimmed), now, cancellationToken)
                .ConfigureAwait(false);
            Proposal? rejected;
            string? refusal;

            try
            {
                (rejected, refusal) = await DecideAsync(cardKey, id,
                    proposal => proposal with { State = ProposalState.Rejected, DecidedUtc = now, OwnerNote = trimmed }, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch
            {
                _mailbox.Withdraw(message.Id, now);

                throw;
            }

            if (rejected is null)
            {
                _mailbox.Withdraw(message.Id, now);

                return ApprovalOutcome.Refused(refusal!);
            }

            await LogAsync(cardKey, ProposalText.LogRejected,
                trimmed is null ? $"Rejected proposal \"{rejected.Title}\"" : $"Rejected proposal \"{rejected.Title}\": {trimmed}", null, rejected.Id,
                cancellationToken).ConfigureAwait(false);

            return new ApprovalOutcome(rejected, null, []);
        }
        finally
        {
            _decisions.Release();
        }
    }

    /// <summary>
    /// Makes the card, records where it came from, marks the proposal approved and tells the proposer;
    /// then links and starts as the owner chose. A card that could not be made leaves the proposal
    /// waiting. Anything that fails after the card exists is a problem on an approved proposal.
    /// </summary>
    public async Task<ApprovalOutcome> ApproveAsync(string cardKey, string id, ApprovalChoices choices, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(choices);

        string? title = choices.Title?.Trim();

        if (title is { Length: 0 })
        {
            return ApprovalOutcome.Refused("The title is empty.");
        }

        if (title is { Length: > ProposalText.MaxTitleLength })
        {
            return ApprovalOutcome.Refused($"The title is {title.Length} characters; the most is {ProposalText.MaxTitleLength}.");
        }

        Proposal approved;
        Workstream proposer;
        Workstream made;
        ProposalKind kind;

        await _decisions.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            (Proposal? waiting, string? notWaiting) = await WaitingAsync(cardKey, id, cancellationToken).ConfigureAwait(false);

            if (waiting is null)
            {
                return ApprovalOutcome.Refused(notWaiting!);
            }

            IReadOnlyList<Workstream> cards = await Task.Run(_cards, cancellationToken).ConfigureAwait(false);

            if (cards.FirstOrDefault(card => Same(card.Key, cardKey)) is not { } found)
            {
                return ApprovalOutcome.Refused(
                    $"The proposing card {cardKey} is no longer on the board, so its directories are not known and no card was made.");
            }

            proposer = found;
            kind = choices.Kind ?? waiting.Kind;
            int depth = ((await _store.ReadAsync(cardKey, cancellationToken).ConfigureAwait(false)).Origin?.Depth ?? 0) + 1;

            try
            {
                made = await _host.CreateCardAsync(new ProposedCard(title ?? waiting.Title, waiting.Opening, proposer.WorkingDirectory,
                    proposer.AddDirectories, choices.Stage ?? proposer.Column, choices.Area ?? proposer.Area, waiting.Issue), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                return ApprovalOutcome.Refused($"The card could not be made, so the proposal is still waiting: {exception.Message}");
            }

            DateTimeOffset now = _clock.UtcNow;

            await _store.UpdateAsync(made.Key, current => current with
            {
                Origin = new ProposalOrigin(proposer.Key, proposer.Title, waiting.Id, depth, kind, waiting.Brief, waiting.DoneCriteria,
                    waiting.ReportBack, now),
            }, cancellationToken).ConfigureAwait(false);

            (Proposal? marked, _) = await DecideAsync(cardKey, id, proposal => proposal with
            {
                State = ProposalState.Approved,
                DecidedUtc = now,
                Kind = kind,
                WaitForIt = choices.WaitForIt ?? proposal.WaitForIt,
                MadeCardKey = made.Key,
                MadeCardTitle = made.Title,
            }, cancellationToken).ConfigureAwait(false);

            approved = marked ?? throw new InvalidOperationException(
                $"Proposal {id} of card {cardKey} stopped waiting while it was being approved; card {made.Key} was made for it.");
        }
        finally
        {
            _decisions.Release();
        }

        List<string> problems = [];

        // The card exists and the proposal says so: a message that cannot be queued is a problem the owner is shown, never a reason to undo either.
        try
        {
            await TellAsync(approved, ProposalText.ApprovedKind, ProposalText.Approved(approved, made.Title, made.Key), _clock.UtcNow, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            problems.Add($"Card \"{proposer.Title}\" was not told of the approval: {exception.Message}");
        }

        await LogAsync(cardKey, ProposalText.LogApproved, $"Proposal \"{approved.Title}\" approved as card \"{made.Title}\"", made.Key, approved.Id,
            cancellationToken).ConfigureAwait(false);
        await LogAsync(made.Key, ProposalText.LogMade, $"Made from proposal \"{approved.Title}\" of card \"{proposer.Title}\"", proposer.Key,
            approved.Id, cancellationToken).ConfigureAwait(false);

        if (approved.WaitForIt
            && await _host.LinkAsync(approved, proposer, made, cancellationToken).ConfigureAwait(false) is { } unlinked)
        {
            problems.Add($"Card \"{proposer.Title}\" was not linked as blocked by \"{made.Title}\": {unlinked}");
        }

        if (choices.StartNow)
        {
            string? unstarted = kind == ProposalKind.Fork
                ? await _host.StartForkAsync(proposer, made, approved.Opening, cancellationToken).ConfigureAwait(false)
                : await _host.StartFreshAsync(made, cancellationToken).ConfigureAwait(false);

            if (unstarted is not null)
            {
                problems.Add($"Card \"{made.Title}\" ({made.Key}) was made. {unstarted}");
            }
        }

        if (problems.Count == 0)
        {
            return new ApprovalOutcome(approved, null, []);
        }

        string said = string.Join(" ", problems);
        (Proposal? noted, _) = await ChangeAsync(cardKey, id, proposal => proposal with { StartProblem = said }, cancellationToken).ConfigureAwait(false);

        await LogAsync(made.Key, ProposalText.LogProblem, said, proposer.Key, approved.Id, cancellationToken).ConfigureAwait(false);

        return new ApprovalOutcome(noted ?? approved, null, problems);
    }

    /// <summary>
    /// A card made from a proposal reports to the card that proposed it: the report is kept on the
    /// proposal, replacing any earlier one, and delivered to the proposing card each time.
    /// </summary>
    public async Task<ReportOutcome> ReportBackAsync(
        string cardKey, string cardTitle, string sessionId, string? text, string? file, CancellationToken cancellationToken)
    {
        if ((await _store.ReadAsync(cardKey, cancellationToken).ConfigureAwait(false)).Origin is not { } origin)
        {
            return new ReportOutcome(null, null, $"Card {cardKey} was not made from a proposal, so there is no proposing card to report to.");
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return new ReportOutcome(null, null, "text is required.");
        }

        if (text.Length > ProposalText.MaxReportLength)
        {
            return new ReportOutcome(null, null, $"text is {text.Length} characters; the most is {ProposalText.MaxReportLength}.");
        }

        string? document = string.IsNullOrWhiteSpace(file) ? null : file.Trim();

        if (document is not null && await Task.Run(() => RefuseFile(document, "file"), cancellationToken).ConfigureAwait(false) is { } unusable)
        {
            return new ReportOutcome(null, null, unusable);
        }

        bool proposerOnBoard = await Task.Run(() => _cards().Any(card => Same(card.Key, origin.ProposerKey)), cancellationToken).ConfigureAwait(false);
        DateTimeOffset now = _clock.UtcNow;
        (Proposal? reported, _) = proposerOnBoard
            ? await ChangeAsync(origin.ProposerKey, origin.ProposalId,
                proposal => proposal with { Report = new ProposalReport(text, document, now, sessionId) }, cancellationToken).ConfigureAwait(false)
            : (null, null);

        if (reported is null)
        {
            return new ReportOutcome(null, null,
                $"The proposing card \"{origin.ProposerTitle}\" ({origin.ProposerKey}) or its proposal {origin.ProposalId} is no longer on the board; the report was not delivered.");
        }

        string framed = ProposalText.Report(cardTitle, cardKey, origin.ProposalId, text, document);
        SessionMessage message = _kinds.Create(origin.ProposerKey, null, ProposalText.ReportKind, framed, now) with
        {
            Attributes = new Dictionary<string, string> { ["proposal"] = origin.ProposalId },
        };

        if (framed.Length > SessionMessage.MaxTextLength)
        {
            string pointer = Path.Combine(_paths.FolderFor(origin.ProposerKey), ProposalText.PointerFolder, $"{message.Id}.txt");

            Directory.CreateDirectory(Path.GetDirectoryName(pointer)!);
            await File.WriteAllTextAsync(pointer, framed, Encoding, cancellationToken).ConfigureAwait(false);
            message = message with
            {
                Text = ProposalText.ReportInFile(cardTitle, cardKey, origin.ProposalId, framed.Length),
                Pointer = pointer,
            };
        }

        await _mailbox.EnqueueAsync(message, cancellationToken).ConfigureAwait(false);
        await LogAsync(cardKey, ProposalText.LogReportSent, text, origin.ProposerKey, message.Id, cancellationToken).ConfigureAwait(false);
        await LogAsync(origin.ProposerKey, ProposalText.LogReportReceived, text, cardKey, message.Id, cancellationToken).ConfigureAwait(false);

        return new ReportOutcome(reported, message.Id, null);
    }

    private (Checked? Asked, string? Refusal) Check(ProposalRequest request)
    {
        string title = request.Title?.Trim() ?? string.Empty;

        if (title.Length == 0)
        {
            return (null, "title is required.");
        }

        if (title.Length > ProposalText.MaxTitleLength)
        {
            return (null, $"title is {title.Length} characters; the most is {ProposalText.MaxTitleLength}.");
        }

        if (string.IsNullOrWhiteSpace(request.Opening))
        {
            return (null, "opening is required.");
        }

        if (request.Opening.Length > ProposalText.MaxOpeningLength)
        {
            return (null, $"opening is {request.Opening.Length} characters; the most is {ProposalText.MaxOpeningLength}.");
        }

        if (string.IsNullOrWhiteSpace(request.Brief))
        {
            return (null, "brief is required: the full path of a file describing the work.");
        }

        string brief = request.Brief.Trim();

        if (RefuseFile(brief, "brief") is { } unusable)
        {
            return (null, unusable);
        }

        long size = new FileInfo(brief).Length;

        if (size > ProposalText.MaxBriefBytes)
        {
            return (null, $"brief {brief} is {size} bytes; the most is {ProposalText.MaxBriefBytes}.");
        }

        if (request.DoneCriteria is not { Count: > 0 } lines)
        {
            return (null, $"done_criteria is required: 1 to {ProposalText.MaxCriteria} short lines.");
        }

        if (lines.Count > ProposalText.MaxCriteria)
        {
            return (null, $"done_criteria has {lines.Count} lines; the most is {ProposalText.MaxCriteria}.");
        }

        List<string> criteria = [.. lines.Select(line => line?.Trim() ?? string.Empty)];

        if (criteria.Any(line => line.Length == 0))
        {
            return (null, "A done_criteria line is empty.");
        }

        if (criteria.FirstOrDefault(line => line.Length > ProposalText.MaxCriterionLength || line.Contains('\n')) is { } longLine)
        {
            return (null,
                $"The done_criteria line starting '{longLine[..Math.Min(40, longLine.Length)].ReplaceLineEndings(" ")}' is not one line of at most {ProposalText.MaxCriterionLength} characters.");
        }

        ProposalKind? kind = request.Kind?.Trim().ToLowerInvariant() switch
        {
            "fork" => ProposalKind.Fork,
            "fresh" => ProposalKind.Fresh,
            _ => null,
        };

        if (kind is null)
        {
            return (null, "kind is required: fork or fresh.");
        }

        string? issue = null;

        if (!string.IsNullOrWhiteSpace(request.Issue) && (issue = WorkIssue.Normalised(request.Issue)) is null)
        {
            return (null, WorkIssue.Refusal);
        }

        string? reportBack = string.IsNullOrWhiteSpace(request.ReportBack) ? null : request.ReportBack.Trim();

        if (reportBack is { Length: > ProposalText.MaxReportBackLength })
        {
            return (null, $"report_back is {reportBack.Length} characters; the most is {ProposalText.MaxReportBackLength}.");
        }

        IReadOnlyList<Workstream> cards = _cards();

        if (cards.FirstOrDefault(card => Same(card.Key, request.CardKey)) is not { } proposer)
        {
            return (null, $"The card {request.CardKey} that launched this session is no longer on the board.");
        }

        if (proposer.IsArchived)
        {
            return (null, $"Card \"{proposer.Title}\" ({proposer.Key}) is archived; an archived card cannot propose.");
        }

        string briefPath = Path.GetFullPath(brief);

        if (cards.FirstOrDefault(card => !Same(card.Key, proposer.Key) && SamePath(_handover(card), briefPath)) is { } owner)
        {
            return (null, $"brief {brief} is the handover notes of card \"{owner.Title}\" ({owner.Key}); a brief is a file of its own.");
        }

        if (kind == ProposalKind.Fork && string.IsNullOrWhiteSpace(proposer.LastSessionId))
        {
            return (null, $"kind fork needs a session to fork from, and card {proposer.Key} has no session on record.");
        }

        return (new Checked(title, request.Opening, brief, criteria, kind.Value, issue, reportBack), null);
    }

    private static string? RefuseFile(string path, string what)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            return $"{what} must be a full path; '{path}' is not.";
        }

        if (Directory.Exists(path))
        {
            return $"{what} {path} is a folder, not a file.";
        }

        return File.Exists(path) ? null : $"{what} {path} does not exist.";
    }

    private async Task<(Proposal? Proposal, string? Refusal)> WaitingAsync(string cardKey, string id, CancellationToken cancellationToken)
    {
        Proposal? found = (await _store.ReadAsync(cardKey, cancellationToken).ConfigureAwait(false)).Proposals
            .FirstOrDefault(proposal => Same(proposal.Id, id));

        return found switch
        {
            null => (null, ProposalText.NoSuch(id, cardKey)),
            { IsWaiting: false } => (null, ProposalText.NotWaiting(found)),
            _ => (found, null),
        };
    }

    /// <summary>Moves a proposal out of waiting. One that another hand already decided is refused, naming its state.</summary>
    private Task<(Proposal? Proposal, string? Refusal)> DecideAsync(
        string cardKey, string id, Func<Proposal, Proposal> decide, CancellationToken cancellationToken) =>
        ChangeAsync(cardKey, id, decide, cancellationToken, onlyWaiting: true);

    private async Task<(Proposal? Proposal, string? Refusal)> ChangeAsync(
        string cardKey, string id, Func<Proposal, Proposal> change, CancellationToken cancellationToken, bool onlyWaiting = false)
    {
        Proposal? changed = null;
        string? refusal = null;

        await _store.UpdateAsync(cardKey, current =>
        {
            List<Proposal> proposals = [.. current.Proposals];
            int index = proposals.FindIndex(proposal => Same(proposal.Id, id));

            if (index < 0)
            {
                refusal = ProposalText.NoSuch(id, cardKey);

                return current;
            }

            if (onlyWaiting && !proposals[index].IsWaiting)
            {
                refusal = ProposalText.NotWaiting(proposals[index]);

                return current;
            }

            changed = change(proposals[index]);
            proposals[index] = changed;

            return current with { Proposals = Pruned(proposals) };
        }, cancellationToken).ConfigureAwait(false);

        return (changed, refusal);
    }

    private static List<Proposal> Pruned(List<Proposal> proposals)
    {
        HashSet<string> dropped = [.. proposals
            .Where(proposal => proposal.State is ProposalState.Rejected or ProposalState.Withdrawn)
            .OrderByDescending(proposal => proposal.DecidedUtc)
            .Skip(ProposalText.ClosedKept)
            .Select(proposal => proposal.Id)];

        return dropped.Count == 0 ? proposals : [.. proposals.Where(proposal => !dropped.Contains(proposal.Id))];
    }

    private async Task<SessionMessage> TellAsync(Proposal proposal, string kind, string text, DateTimeOffset now, CancellationToken cancellationToken)
    {
        SessionMessage message = _kinds.Create(proposal.CardKey, null, kind, text, now) with
        {
            Attributes = new Dictionary<string, string> { ["proposal"] = proposal.Id },
        };

        await _mailbox.EnqueueAsync(message, cancellationToken).ConfigureAwait(false);

        return message;
    }

    private Task LogAsync(string cardKey, string kind, string text, string? related, string reference, CancellationToken cancellationToken) =>
        _log.AppendAsync(cardKey, new CardLogEntry(_clock.UtcNow, kind, text, related, reference), cancellationToken);

    private static string NewId(List<Proposal> proposals)
    {
        while (true)
        {
            string id = Proposal.NewId();

            if (!proposals.Any(proposal => Same(proposal.Id, id)))
            {
                return id;
            }
        }
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool SamePath(string left, string right) =>
        Path.IsPathFullyQualified(left) && string.Equals(Path.GetFullPath(left), right, StringComparison.OrdinalIgnoreCase);

    private sealed record Checked(
        string Title, string Opening, string Brief, IReadOnlyList<string> Criteria, ProposalKind Kind, string? Issue, string? ReportBack);
}
