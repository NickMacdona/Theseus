using System.Text;
using System.Text.Json;
using Theseus.Core.Diagnostics;
using Theseus.Core.Persistence;

namespace Theseus.Core.Mailbox;

/// <summary>
/// The mailbox, as files: <c>&lt;root&gt;/&lt;card&gt;/pending/&lt;time&gt;-&lt;id&gt;.json</c>.
///
/// A message leaves <c>pending</c> for <c>delivered</c> when it is claimed, and whoever takes it out
/// first holds a marker created beside it. Creating a file that must not already exist is the one
/// step only a single caller can ever complete, however many hooks in however many processes try at
/// once. A bare move is not: two callers that open the same file a moment apart can both be told
/// their rename succeeded, because the second renames the file to the name it already has.
/// </summary>
public sealed class FileSessionMailbox : ISessionMailbox
{
    /// <summary>How long delivered, closed and expired records are kept before a sweep prunes them.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(14);

    public const string ExpiredBeforeDelivery = "expired before delivery";

    private const string TakenMarker = ".taken";

    private static readonly TimeSpan AbandonedMarkerAge = TimeSpan.FromMinutes(2);

    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _root;
    private readonly MessageKinds _kinds;

    public FileSessionMailbox(string root, MessageKinds kinds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(kinds);

        _root = root;
        _kinds = kinds;
    }

    /// <inheritdoc />
    public async Task EnqueueAsync(SessionMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        MessageKindInfo rules = _kinds.Require(message.Kind);
        string pending = Path.Combine(Validated(message), MailboxPath.PendingFolder);
        string name = MailboxPath.FileName(message);
        string temporary = Path.Combine(pending, $"{name}.{Guid.NewGuid():N}.tmp");

        Directory.CreateDirectory(pending);

        try
        {
            await File.WriteAllTextAsync(temporary, Serialise(new StoredMessage(message, rules)), Encoding, cancellationToken)
                .ConfigureAwait(false);
            File.Move(temporary, Path.Combine(pending, name));
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Cards()
    {
        if (!Directory.Exists(_root))
        {
            return [];
        }

        return [.. Directory.EnumerateDirectories(_root)
            .Select(directory => Path.GetFileName(directory))
            .Where(MailboxPath.IsCardKey)
            .OrderBy(card => card, StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc />
    public IReadOnlyList<SessionMessage> Pending(string cardKey) =>
        [.. Read(cardKey, MailboxPath.PendingFolder).Select(file => file.Stored.Message)];

    /// <inheritdoc />
    public IReadOnlyList<SessionMessage> Claim(string cardKey, string sessionId, string hookEvent, DateTimeOffset now)
    {
        if (!MailboxPath.IsSessionId(sessionId) || MailboxPath.Card(_root, cardKey) is not { } card)
        {
            return [];
        }

        List<SessionMessage> claimed = [];
        int remaining = DeliveryPolicy.TotalBudget;

        foreach ((string path, StoredMessage stored) in Read(cardKey, MailboxPath.PendingFolder))
        {
            SessionMessage message = stored.Message;

            if (!DeliveryPolicy.Allows(hookEvent, stored.Rules)
                || !IsFor(message, sessionId)
                || message.ExpiresUtc is { } expires && expires <= now)
            {
                continue;
            }

            int cost = message.Render().Length + DeliveryPolicy.Separator.Length;

            // Stops rather than skips: a later, shorter message overtaking this one would break the order.
            if (cost > remaining)
            {
                break;
            }

            if (Take(card, path, stored, sessionId, hookEvent, now))
            {
                claimed.Add(message);
                remaining -= cost;
            }
        }

        return claimed;
    }

    /// <inheritdoc />
    public SessionMessage? ClaimOne(string messageId, string sessionId, string hookEvent, DateTimeOffset now)
    {
        if (!MailboxPath.IsSessionId(sessionId) || Find(messageId, MailboxPath.PendingFolder) is not { } found)
        {
            return null;
        }

        return Take(found.Card, found.Path, found.Stored, sessionId, hookEvent, now) ? found.Stored.Message : null;
    }

    /// <inheritdoc />
    public IReadOnlyList<DeliveryReceipt> Delivered(string cardKey) =>
        [.. Read(cardKey, MailboxPath.DeliveredFolder)
            .Where(file => file.Stored.Receipt is not null)
            .Select(file => new DeliveryReceipt(file.Stored.Message, file.Stored.Receipt!.SessionId,
                file.Stored.Receipt.HookEvent, file.Stored.Receipt.DeliveredUtc, file.Stored.Receipt.SeenUtc))];

    /// <inheritdoc />
    public bool Withdraw(string messageId)
    {
        if (Find(messageId, MailboxPath.PendingFolder) is not { } found)
        {
            return false;
        }

        return Leave(found.Path, destination: null, stored: null);
    }

    /// <inheritdoc />
    public void Confirm(string messageId, DateTimeOffset seenUtc)
    {
        if (Find(messageId, MailboxPath.DeliveredFolder) is not { } found
            || found.Stored.Receipt is not { SeenUtc: null } receipt)
        {
            return;
        }

        Replace(found.Path, found.Stored with { Receipt = receipt with { SeenUtc = seenUtc } });
    }

    /// <inheritdoc />
    public bool Close(string messageId, string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return Find(messageId, MailboxPath.DeliveredFolder) is { } found
               && SetAside(found.Card, found.Path, found.Stored with { Closure = null }, MailboxPath.ClosedFolder, reason, now);
    }

    /// <inheritdoc />
    public int Sweep(DateTimeOffset now)
    {
        int expired = 0;
        int pruned = 0;

        foreach (string cardKey in Cards())
        {
            string card = Path.Combine(_root, cardKey);

            Recover(card, now);

            foreach ((string path, StoredMessage stored) in Read(cardKey, MailboxPath.PendingFolder))
            {
                if (stored.Message.ExpiresUtc is { } expires && expires <= now
                    && SetAside(card, path, stored, MailboxPath.ExpiredFolder, ExpiredBeforeDelivery, now))
                {
                    expired++;
                }
            }

            pruned += Prune(Path.Combine(card, MailboxPath.DeliveredFolder), now)
                      + Prune(Path.Combine(card, MailboxPath.ExpiredFolder), now)
                      + Prune(Path.Combine(card, MailboxPath.ClosedFolder), now);
        }

        if (expired > 0 || pruned > 0)
        {
            TheseusLog.Information(
                "Mailbox sweep: {Expired} message(s) expired undelivered and were set aside; {Pruned} record(s) older than {Days} days were removed",
                expired, pruned, Retention.TotalDays);
        }

        return expired;
    }

    /// <summary>What was set aside as expired for a card, with the reason, oldest first.</summary>
    public IReadOnlyList<(SessionMessage Message, string Reason, DateTimeOffset AtUtc)> Expired(string cardKey) =>
        SetAsideIn(cardKey, MailboxPath.ExpiredFolder);

    /// <summary>What was closed after delivery for a card, with the reason, oldest first.</summary>
    public IReadOnlyList<(SessionMessage Message, string Reason, DateTimeOffset AtUtc)> Closed(string cardKey) =>
        SetAsideIn(cardKey, MailboxPath.ClosedFolder);

    private string Validated(SessionMessage message)
    {
        if (!MailboxPath.IsToken(message.Id))
        {
            throw new ArgumentException($"'{message.Id}' is not a message identifier. Use SessionMessage.NewId().", nameof(message));
        }

        if (MailboxPath.Card(_root, message.CardKey) is not { } card)
        {
            throw new ArgumentException($"'{message.CardKey}' is not a card key.", nameof(message));
        }

        if (message.SessionId is not null && !MailboxPath.IsSessionId(message.SessionId))
        {
            throw new ArgumentException($"'{message.SessionId}' is not a session identifier.", nameof(message));
        }

        if (string.IsNullOrWhiteSpace(message.Text))
        {
            throw new ArgumentException("A message needs some text.", nameof(message));
        }

        if (message.Text.Length > SessionMessage.MaxTextLength)
        {
            throw new ArgumentException(
                $"A message's text is limited to {SessionMessage.MaxTextLength} characters and this one has {message.Text.Length}. Put the detail in a file and pass its path as the pointer.",
                nameof(message));
        }

        if (message.Pointer is { Length: > SessionMessage.MaxPointerLength })
        {
            throw new ArgumentException(
                $"A message's pointer is limited to {SessionMessage.MaxPointerLength} characters and this one has {message.Pointer.Length}.",
                nameof(message));
        }

        return card;
    }

    private static bool IsFor(SessionMessage message, string sessionId) =>
        message.SessionId is null || string.Equals(message.SessionId, sessionId, StringComparison.OrdinalIgnoreCase);

    private static bool Take(string card, string path, StoredMessage stored, string sessionId, string hookEvent, DateTimeOffset now) =>
        Leave(path, Path.Combine(card, MailboxPath.DeliveredFolder, Path.GetFileName(path)),
            stored with { Receipt = new StoredReceipt(sessionId, hookEvent, now, null) });

    private static bool SetAside(string card, string path, StoredMessage stored, string folder, string reason, DateTimeOffset now) =>
        Leave(path, Path.Combine(card, folder, Path.GetFileName(path)),
            stored with { Closure = new StoredClosure(reason, now) });

    /// <summary>
    /// Takes a record out of the folder it is in, for exactly one caller. The marker is the claim;
    /// the record is then written whole to where it is going and removed from where it was. A caller
    /// that gets the marker only after another finished finds the record gone and backs out.
    /// </summary>
    private static bool Leave(string path, string? destination, StoredMessage? stored)
    {
        string marker = path + TakenMarker;

        try
        {
            using FileStream claim = new(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            if (destination is not null && stored is not null)
            {
                Replace(destination, stored);
            }

            File.Delete(path);

            return true;
        }
        finally
        {
            File.Delete(marker);
        }
    }

    /// <summary>
    /// Clears up after a process that died holding a marker. If the record had already reached where
    /// it was going, the copy left behind is removed; otherwise it becomes claimable again.
    /// </summary>
    private static void Recover(string card, DateTimeOffset now)
    {
        foreach (string folder in (string[])[MailboxPath.PendingFolder, MailboxPath.DeliveredFolder])
        {
            string directory = Path.Combine(card, folder);

            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (string marker in Directory.EnumerateFiles(directory, $"*{TakenMarker}"))
            {
                if (now - File.GetLastWriteTimeUtc(marker) < AbandonedMarkerAge)
                {
                    continue;
                }

                string record = marker[..^TakenMarker.Length];
                string name = Path.GetFileName(record);
                string[] next = folder == MailboxPath.PendingFolder
                    ? [MailboxPath.DeliveredFolder, MailboxPath.ExpiredFolder]
                    : [MailboxPath.ClosedFolder];

                if (next.Any(arrived => File.Exists(Path.Combine(card, arrived, name))))
                {
                    File.Delete(record);
                }

                File.Delete(marker);
                TheseusLog.Warning("Cleared the abandoned mailbox marker {Marker}", marker);
            }
        }
    }

    private static void Replace(string path, StoredMessage stored)
    {
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(temporary, Serialise(stored), Encoding);

        // A reader can hold the record for a moment, which refuses the swap; it is retried.
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temporary, path, overwrite: true);

                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && attempt < 9)
            {
                Thread.Sleep(20);
            }
        }
    }

    private static int Prune(string directory, DateTimeOffset now)
    {
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        int pruned = 0;

        foreach (string path in Directory.EnumerateFiles(directory))
        {
            if (now - File.GetLastWriteTimeUtc(path) > Retention)
            {
                File.Delete(path);
                pruned++;
            }
        }

        return pruned;
    }


    private IReadOnlyList<(SessionMessage Message, string Reason, DateTimeOffset AtUtc)> SetAsideIn(string cardKey, string folder) =>
        [.. Read(cardKey, folder)
            .Where(file => file.Stored.Closure is not null)
            .Select(file => (file.Stored.Message, file.Stored.Closure!.Reason, file.Stored.Closure.AtUtc))];

    private (string Card, string Path, StoredMessage Stored)? Find(string? messageId, string folder)
    {
        if (!MailboxPath.IsToken(messageId))
        {
            return null;
        }

        foreach (string cardKey in Cards())
        {
            foreach ((string path, StoredMessage stored) in Read(cardKey, folder, $"*-{messageId}.json"))
            {
                if (string.Equals(stored.Message.Id, messageId, StringComparison.Ordinal))
                {
                    return (Path.Combine(_root, cardKey), path, stored);
                }
            }
        }

        return null;
    }

    private IReadOnlyList<(string Path, StoredMessage Stored)> Read(string cardKey, string folder, string pattern = "*.json")
    {
        if (MailboxPath.Card(_root, cardKey) is not { } card)
        {
            return [];
        }

        string directory = Path.Combine(card, folder);

        if (!Directory.Exists(directory))
        {
            return [];
        }

        List<(string Path, StoredMessage Stored)> read = [];

        foreach (string path in Directory.EnumerateFiles(directory, pattern).Order(StringComparer.Ordinal))
        {
            if (Parse(path) is { } stored)
            {
                read.Add((path, stored));
            }
        }

        return read;
    }

    /// <summary>Null for a file another process moved away between the listing and the read.</summary>
    private static StoredMessage? Parse(string path)
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            return JsonSerializer.Deserialize<StoredMessage>(stream, TheseusJson.Readable) is { Message: not null, Rules: not null } stored
                ? stored
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        catch (JsonException exception)
        {
            TheseusLog.Warning("Skipped the mailbox file {Path}, which could not be read: {Reason}", path, exception.Message);

            return null;
        }
    }

    private static string Serialise(StoredMessage stored) => JsonSerializer.Serialize(stored, TheseusJson.Readable);
}
