using System.Text.Json;
using Theseus.Model.Persistence;

namespace Theseus.Model.Projects;

/// <summary>The send-backs each card shows until it reports again, by card, kept across restarts.</summary>
public sealed class SentBackBook
{
    private readonly JsonDocumentStore<Dictionary<string, SentBack>> _store;
    private readonly object _gate = new();
    private Dictionary<string, SentBack>? _sent;

    /// <summary>Creates the book over its file, read when first asked.</summary>
    public SentBackBook(string path, StoreHealth? health = null) =>
        _store = new JsonDocumentStore<Dictionary<string, SentBack>>(path, "what you sent back", StoreFailureMode.ReadOnly, health,
            options: JsonSerializerOptions.Default);

    /// <summary>What was last sent back to a card and not yet answered, or null.</summary>
    public SentBack? Of(string cardKey)
    {
        lock (_gate)
        {
            return Sent().GetValueOrDefault(cardKey);
        }
    }

    /// <summary>Records a send-back, replacing an earlier one to the same card.</summary>
    public void Add(SentBack sent)
    {
        ArgumentNullException.ThrowIfNull(sent);

        lock (_gate)
        {
            Dictionary<string, SentBack> all = Sent();
            all[sent.CardKey] = sent;
            _store.Save(all);
        }
    }

    /// <summary>The card has reported again, so its send-back is answered; whether there was one.</summary>
    public bool Answered(string cardKey)
    {
        lock (_gate)
        {
            Dictionary<string, SentBack> all = Sent();

            if (!all.Remove(cardKey))
            {
                return false;
            }

            _store.Save(all);

            return true;
        }
    }

    private Dictionary<string, SentBack> Sent() =>
        _sent ??= new Dictionary<string, SentBack>(_store.Load() ?? [], StringComparer.OrdinalIgnoreCase);
}
