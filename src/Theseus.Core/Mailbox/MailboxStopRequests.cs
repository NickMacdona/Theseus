using System.Text;
using Theseus.Core.Abstractions;
using Theseus.Core.Diagnostics;
using Theseus.Core.Stopping;

namespace Theseus.Core.Mailbox;

/// <summary>
/// Stop requests kept in the mailbox, as messages of kind <see cref="MessageKinds.Stop"/>. Everything
/// that asks, routes and closes goes on speaking <see cref="IStopRequestStore"/>; only where the
/// request waits has changed.
/// </summary>
public sealed class MailboxStopRequests : IStopRequestStore
{
    public const string ExpiredAfterDelivery = "expired after delivery";

    public const string Retired = "retired";

    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly ISessionMailbox _mailbox;
    private readonly SessionIndex _index;
    private readonly string _mailboxRoot;
    private readonly ISystemClock _clock;

    public MailboxStopRequests(ISessionMailbox mailbox, TheseusPaths paths, ISystemClock clock)
    {
        ArgumentNullException.ThrowIfNull(mailbox);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(clock);

        _mailbox = mailbox;
        _index = new SessionIndex(paths.SessionIndexDirectory);
        _mailboxRoot = paths.MailboxRoot;
        _clock = clock;
    }

    /// <inheritdoc />
    public void Write(PendingStopRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!MailboxPath.IsSessionId(request.SessionId))
        {
            TheseusLog.Warning("A stop request was not written: {SessionId} is not a session id", request.SessionId);

            return;
        }

        // Asking again while the request still waits is the same stop, so it keeps the moment it was first asked.
        if (Waiting(request.SessionId) is { } waiting)
        {
            request = request with { RequestedUtc = waiting.RequestedUtc };
        }

        try
        {
            Cancel(request.SessionId);

            string id = SessionMessage.NewId();

            // The mailbox is asynchronous and this interface is not. Its file writes do not capture
            // a context, so waiting here cannot deadlock the dispatcher.
            _mailbox.EnqueueAsync(StopMessage.From(request, id, DetailFor(request, id)), CancellationToken.None)
                .GetAwaiter().GetResult();

            // A session the board did not launch has no card in its environment; this is how its hook finds the stop.
            if (_index.Find(request.SessionId) is not { } indexed)
            {
                _index.Write(new SessionIndexEntry(request.SessionId, request.WorkstreamKey, null, false, _clock.UtcNow));
            }
            else if (!string.Equals(indexed.CardKey, request.WorkstreamKey, StringComparison.OrdinalIgnoreCase))
            {
                _index.Write(indexed with { CardKey = request.WorkstreamKey, WrittenUtc = _clock.UtcNow });
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Warning(exception, "A stop request for {SessionId} could not be written to the mailbox", request.SessionId);
        }
    }

    /// <inheritdoc />
    public bool Cancel(string sessionId)
    {
        bool cancelled = false;

        foreach (SessionMessage message in PendingStops().Where(message => IsFor(message, sessionId)))
        {
            cancelled |= _mailbox.Withdraw(message.Id);
        }

        return cancelled;
    }

    /// <inheritdoc />
    public PendingStopRequest? Claim(string sessionId)
    {
        foreach (SessionMessage message in PendingStops().Where(message => IsFor(message, sessionId)))
        {
            if (_mailbox.ClaimOne(message.Id, sessionId, HookEvents.Stop, _clock.UtcNow) is { } claimed)
            {
                return Request(claimed);
            }
        }

        return null;
    }

    /// <inheritdoc />
    public PendingStopRequest? Waiting(string sessionId) =>
        PendingStops().Where(message => IsFor(message, sessionId)).Select(Request).OfType<PendingStopRequest>().FirstOrDefault();

    /// <inheritdoc />
    public IReadOnlyList<PendingStopRequest> Pending() =>
        [.. PendingStops().Select(Request).OfType<PendingStopRequest>()];

    /// <inheritdoc />
    public IReadOnlyList<PendingStopRequest> Handed() =>
        [.. DeliveredStops().Select(receipt => Request(receipt.Message)).OfType<PendingStopRequest>()];

    /// <inheritdoc />
    public PendingStopRequest? Delivered(string? sessionId) =>
        DeliveredStop(sessionId) is { } receipt ? Request(receipt.Message) : null;

    /// <inheritdoc />
    public bool Retire(string? sessionId)
    {
        bool retired = false;

        foreach (DeliveryReceipt receipt in DeliveredStops().Where(receipt => IsFor(receipt.Message, sessionId)))
        {
            retired |= _mailbox.Close(receipt.Message.Id, Retired, _clock.UtcNow);
        }

        return retired;
    }

    /// <inheritdoc />
    public int Sweep(DateTimeOffset now)
    {
        int gone = _mailbox.Sweep(now);

        // A delivered stop nobody finished stays armed until it is closed: the next board to start
        // would type /exit for it.
        foreach (DeliveryReceipt receipt in DeliveredStops())
        {
            if (receipt.Message.ExpiresUtc is { } expires && expires <= now
                && _mailbox.Close(receipt.Message.Id, ExpiredAfterDelivery, now))
            {
                gone++;
            }
        }

        return gone;
    }

    private static bool IsFor(SessionMessage message, string? sessionId) =>
        MailboxPath.IsSessionId(sessionId)
        && string.Equals(message.SessionId, sessionId, StringComparison.OrdinalIgnoreCase);

    private IEnumerable<SessionMessage> PendingStops() =>
        _mailbox.Cards().SelectMany(_mailbox.Pending).Where(StopMessage.IsStop);

    private IEnumerable<DeliveryReceipt> DeliveredStops() =>
        _mailbox.Cards().SelectMany(_mailbox.Delivered).Where(receipt => StopMessage.IsStop(receipt.Message));

    private DeliveryReceipt? DeliveredStop(string? sessionId) =>
        _mailbox.Cards()
            .Select(card => StopMessage.DeliveredStop(_mailbox.Delivered(card), sessionId))
            .OfType<DeliveryReceipt>()
            .MaxBy(receipt => receipt.DeliveredUtc);

    private string? DetailFor(PendingStopRequest request, string id)
    {
        if (request.Text.Length <= SessionMessage.MaxTextLength)
        {
            return null;
        }

        string directory = Path.Combine(_mailboxRoot, request.WorkstreamKey, MailboxPath.DetailFolder);
        string path = Path.Combine(directory, $"{id}.txt");

        Directory.CreateDirectory(directory);
        File.WriteAllText(path, request.Text, Encoding);

        return path;
    }

    private static PendingStopRequest? Request(SessionMessage message) =>
        StopMessage.ToRequest(message, ReadDetail);

    private static string? ReadDetail(string path)
    {
        try
        {
            return File.ReadAllText(path, Encoding);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
