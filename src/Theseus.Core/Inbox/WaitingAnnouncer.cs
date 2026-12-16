using System.Text.Json;
using Theseus.Core.Persistence;

namespace Theseus.Core.Inbox;

/// <summary>
/// Tells the owner once, outside the window, about each thing that starts waiting on him. What has
/// been announced is kept in a file, so neither a refresh nor a restart announces it again. An item
/// seen while the owner is looking at the Inbox, or while notifications are off, counts as announced.
/// </summary>
public sealed class WaitingAnnouncer
{
    /// <summary>More new items than this at once are announced as one notification giving the count.</summary>
    public const int MostAnnouncedSingly = 3;

    /// <summary>How long an announced item no longer waiting is remembered.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    private readonly string _path;
    private readonly IOwnerNotifier? _notifier;
    private readonly Func<bool> _ownerIsLooking;
    private readonly Func<DateTimeOffset> _now;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, DateTimeOffset>? _announced;

    /// <param name="notifier">Null when the owner has turned notifications off.</param>
    /// <param name="ownerIsLooking">Whether the Inbox is on show in the active window. Called on the UI thread.</param>
    public WaitingAnnouncer(string path, IOwnerNotifier? notifier, Func<bool> ownerIsLooking, Func<DateTimeOffset> now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(ownerIsLooking);
        ArgumentNullException.ThrowIfNull(now);

        _path = path;
        _notifier = notifier;
        _ownerIsLooking = ownerIsLooking;
        _now = now;
    }

    /// <summary>
    /// Records every item not announced before, off the UI thread, and returns what shows them, to
    /// be called on the UI thread.
    /// </summary>
    public async Task<Action> AnnounceAsync(IReadOnlyList<WaitingItem> waiting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(waiting);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            Dictionary<string, DateTimeOffset> announced = _announced ??= await LoadAsync(cancellationToken).ConfigureAwait(false);
            DateTimeOffset now = _now();
            List<WaitingItem> fresh = [.. waiting.Where(item => !announced.ContainsKey(item.Key)).DistinctBy(item => item.Key)];

            foreach (WaitingItem item in fresh)
            {
                announced[item.Key] = now;
            }

            HashSet<string> current = [.. waiting.Select(item => item.Key)];
            List<string> forgotten = [.. announced
                .Where(entry => !current.Contains(entry.Key) && now - entry.Value > Retention)
                .Select(entry => entry.Key)];

            foreach (string key in forgotten)
            {
                announced.Remove(key);
            }

            if (fresh.Count > 0 || forgotten.Count > 0)
            {
                string json = JsonSerializer.Serialize(new AnnouncedFile(announced), TheseusJson.Readable);
                await Task.Run(() => AtomicFile.WriteAllText(_path, json), cancellationToken).ConfigureAwait(false);
            }

            IReadOnlyList<OwnerNotice> notices = fresh.Count switch
            {
                0 => [],
                > MostAnnouncedSingly => [OwnerNoticeText.Summary(fresh.Count)],
                _ => [.. fresh.Select(OwnerNoticeText.For)],
            };

            return () => Show(notices);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Show(IReadOnlyList<OwnerNotice> notices)
    {
        if (_notifier is null || notices.Count == 0 || _ownerIsLooking())
        {
            return;
        }

        foreach (OwnerNotice notice in notices)
        {
            _notifier.Show(notice);
        }
    }

    private async Task<Dictionary<string, DateTimeOffset>> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path))
        {
            return new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        }

        string json = await AtomicFile.ReadAllTextAsync(_path, cancellationToken).ConfigureAwait(false);
        Dictionary<string, DateTimeOffset> announced = JsonSerializer.Deserialize<AnnouncedFile>(json, TheseusJson.Readable)?.Announced
                                                       ?? throw new InvalidDataException($"{_path} does not list the announced items.");

        return new Dictionary<string, DateTimeOffset>(announced, StringComparer.Ordinal);
    }

    private sealed record AnnouncedFile(Dictionary<string, DateTimeOffset> Announced);
}
