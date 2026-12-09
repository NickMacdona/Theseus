using System.Collections.Concurrent;
using Theseus.Core.Cards;

namespace Theseus.Core.Inbox;

/// <summary>
/// The inbox as one <see cref="Section"/> file per card in the card data store, so a card's items
/// go when the card is deleted and two cards never contend for one file. Each card's file is read,
/// changed and written under one gate per card.
/// </summary>
public sealed class CardInbox : IInbox
{
    public const string Section = "inbox";

    /// <summary>Closed items kept per card for the drawer and for sessions re-reading an answer.</summary>
    public const int ClosedKept = 20;

    private readonly ICardDataStore _store;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.OrdinalIgnoreCase);

    public CardInbox(ICardDataStore store) => _store = store;

    public async Task<InboxAdded> AddAsync(InboxRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        string kind = request.Kind == InboxItemKind.Question ? "question" : "step";

        if ((InboxText.RefuseText(request.Text, kind) ?? InboxText.RefuseOptions(request.Options)) is { } refusal)
        {
            throw new ArgumentException(refusal, nameof(request));
        }

        if (request.Kind == InboxItemKind.Step && request.Options.Count > 0)
        {
            throw new ArgumentException("A step has no options.", nameof(request));
        }

        string normalised = InboxText.Normalise(request.Text);

        using IDisposable gate = await EnterAsync(request.CardKey, cancellationToken).ConfigureAwait(false);

        List<InboxItem> items = await ReadAsync(request.CardKey, cancellationToken).ConfigureAwait(false);
        int existing = items.FindIndex(item =>
            item.IsOpen && item.Kind == request.Kind && InboxText.Normalise(item.Text) == normalised);

        if (existing >= 0)
        {
            InboxItem again = items[existing] with
            {
                AskedCount = items[existing].AskedCount + 1,
                LastAskedUtc = request.AtUtc,
            };

            items[existing] = again;
            await WriteAsync(request.CardKey, items, cancellationToken).ConfigureAwait(false);

            return new InboxAdded(again, AlreadyOpen: true);
        }

        InboxItem added = new(
            NewId(items),
            request.CardKey,
            request.SessionId,
            request.Kind,
            request.Text,
            [.. request.Options.Select(option => option.Trim())],
            request.AtUtc,
            InboxItemState.Open,
            1,
            request.AtUtc,
            null,
            null,
            null);

        items.Add(added);
        await WriteAsync(request.CardKey, items, cancellationToken).ConfigureAwait(false);

        return new InboxAdded(added, AlreadyOpen: false);
    }

    public async Task<IReadOnlyList<InboxItem>> ListOpenAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<string> cards = await _store.CardsWithAsync(Section, cancellationToken).ConfigureAwait(false);
        List<InboxItem> open = [];

        foreach (string card in cards)
        {
            using IDisposable gate = await EnterAsync(card, cancellationToken).ConfigureAwait(false);

            open.AddRange((await ReadAsync(card, cancellationToken).ConfigureAwait(false)).Where(item => item.IsOpen));
        }

        return Oldest(open);
    }

    public async Task<IReadOnlyList<InboxItem>> ListForCardAsync(string cardKey, CancellationToken cancellationToken)
    {
        using IDisposable gate = await EnterAsync(cardKey, cancellationToken).ConfigureAwait(false);

        return Oldest(await ReadAsync(cardKey, cancellationToken).ConfigureAwait(false));
    }

    public async Task<InboxItem?> FindAsync(string cardKey, string id, CancellationToken cancellationToken)
    {
        using IDisposable gate = await EnterAsync(cardKey, cancellationToken).ConfigureAwait(false);

        return (await ReadAsync(cardKey, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public Task<InboxOutcome> AnswerAsync(
        string cardKey, string id, string answer, DateTimeOffset atUtc, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(answer))
        {
            return Task.FromResult(InboxOutcome.Refused("The answer is empty."));
        }

        if (answer.Length > InboxText.MaxAnswerLength)
        {
            return Task.FromResult(InboxOutcome.Refused(
                $"The answer is {answer.Length} characters; the most the inbox holds is {InboxText.MaxAnswerLength}."));
        }

        return CloseAsync(cardKey, id, cancellationToken, item => item.Kind != InboxItemKind.Question
                ? $"Inbox item {item.Id} is a step, which is marked done rather than answered."
                : null,
            item => item with
            {
                State = InboxItemState.Answered, Answer = answer.Trim(), ClosedUtc = atUtc, ClosedBy = InboxClosedBy.Owner,
            });
    }

    public Task<InboxOutcome> MarkDoneAsync(
        string cardKey, string id, string? note, DateTimeOffset atUtc, CancellationToken cancellationToken)
    {
        if (note is { Length: > InboxText.MaxAnswerLength })
        {
            return Task.FromResult(InboxOutcome.Refused(
                $"The note is {note.Length} characters; the most the inbox holds is {InboxText.MaxAnswerLength}."));
        }

        return CloseAsync(cardKey, id, cancellationToken, item => item.Kind != InboxItemKind.Step
                ? $"Inbox item {item.Id} is a question, which is answered rather than marked done."
                : null,
            item => item with
            {
                State = InboxItemState.Done,
                Answer = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
                ClosedUtc = atUtc,
                ClosedBy = InboxClosedBy.Owner,
            });
    }

    public Task<InboxOutcome> DropAsync(string cardKey, string id, DateTimeOffset atUtc, CancellationToken cancellationToken) =>
        CloseAsync(cardKey, id, cancellationToken, _ => null,
            item => item with { State = InboxItemState.Dropped, ClosedUtc = atUtc, ClosedBy = InboxClosedBy.Owner });

    public Task<InboxOutcome> WithdrawAsync(string cardKey, string id, DateTimeOffset atUtc, CancellationToken cancellationToken) =>
        CloseAsync(cardKey, id, cancellationToken, _ => null,
            item => item with { State = InboxItemState.Dropped, ClosedUtc = atUtc, ClosedBy = InboxClosedBy.Session });

    private async Task<InboxOutcome> CloseAsync(
        string cardKey,
        string id,
        CancellationToken cancellationToken,
        Func<InboxItem, string?> refuse,
        Func<InboxItem, InboxItem> close)
    {
        using IDisposable gate = await EnterAsync(cardKey, cancellationToken).ConfigureAwait(false);

        List<InboxItem> items = await ReadAsync(cardKey, cancellationToken).ConfigureAwait(false);
        int index = items.FindIndex(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));

        if (index < 0)
        {
            return InboxOutcome.Refused($"There is no inbox item {id} on card {cardKey}.");
        }

        InboxItem current = items[index];

        if (!current.IsOpen)
        {
            return InboxOutcome.Refused($"Inbox item {current.Id} is already {Describe(current.State)}.");
        }

        if (refuse(current) is { } refusal)
        {
            return InboxOutcome.Refused(refusal);
        }

        InboxItem closed = close(current);
        items[index] = closed;
        await WriteAsync(cardKey, Pruned(items), cancellationToken).ConfigureAwait(false);

        return InboxOutcome.Closed(closed);
    }

    public static string Describe(InboxItemState state) => state switch
    {
        InboxItemState.Open => "open",
        InboxItemState.Answered => "answered",
        InboxItemState.Done => "done",
        InboxItemState.Dropped => "dropped",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Not an inbox item state."),
    };

    private static List<InboxItem> Pruned(List<InboxItem> items)
    {
        HashSet<string> keptClosed = [.. items
            .Where(item => !item.IsOpen)
            .OrderByDescending(item => item.ClosedUtc)
            .Take(ClosedKept)
            .Select(item => item.Id)];

        return [.. items.Where(item => item.IsOpen || keptClosed.Contains(item.Id))];
    }

    private static IReadOnlyList<InboxItem> Oldest(IEnumerable<InboxItem> items) =>
        [.. items.OrderBy(item => item.CreatedUtc).ThenBy(item => item.CardKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Id, StringComparer.Ordinal)];

    private static string NewId(List<InboxItem> items)
    {
        while (true)
        {
            string id = Guid.NewGuid().ToString("N")[..8];

            if (!items.Any(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase)))
            {
                return id;
            }
        }
    }

    private async Task<List<InboxItem>> ReadAsync(string cardKey, CancellationToken cancellationToken)
    {
        InboxFile? file = await _store.ReadAsync<InboxFile>(cardKey, Section, cancellationToken).ConfigureAwait(false);

        return file is null ? [] : [.. file.Items];
    }

    private Task WriteAsync(string cardKey, List<InboxItem> items, CancellationToken cancellationToken) =>
        _store.WriteAsync(cardKey, Section, new InboxFile(items), cancellationToken);

    private async Task<IDisposable> EnterAsync(string cardKey, CancellationToken cancellationToken)
    {
        SemaphoreSlim gate = _gates.GetOrAdd(cardKey, _ => new SemaphoreSlim(1, 1));

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        return new Releaser(gate);
    }

    private sealed record InboxFile(IReadOnlyList<InboxItem> Items);

    private sealed class Releaser(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }
}
