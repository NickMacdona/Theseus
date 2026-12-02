using System.Windows.Input;
using Theseus.Model.Persistence;
using Theseus.ViewModels.Primitives;

namespace Theseus.App.ViewModels;

/// <summary>
/// Options › Advanced, Restore from snapshot: the data folder's zipped copies, one of which is restored when Theseus
/// restarts, before any store opens (Nigel, 2026-12-01).
/// </summary>
public sealed class SnapshotsViewModel : ObservableObject
{
    private readonly DataSnapshots _snapshots;
    private readonly Func<string, string, string, bool> _confirm;
    private readonly Action _restart;
    private IReadOnlyList<DataSnapshot> _all = [];
    private DataSnapshot? _chosen;

    /// <param name="snapshots">The data folder's snapshots.</param>
    /// <param name="confirm">Asks the owner a question with a title, the question and the action's label.</param>
    /// <param name="restart">Closes Theseus and starts it again.</param>
    public SnapshotsViewModel(DataSnapshots snapshots, Func<string, string, string, bool> confirm, Action restart)
    {
        _snapshots = snapshots;
        _confirm = confirm;
        _restart = restart;
        RestoreCommand = new Command(_ => Restore(), _ => Chosen is not null, this);
    }

    /// <summary>Every snapshot kept, newest first.</summary>
    public IReadOnlyList<DataSnapshot> All
    {
        get => _all;
        private set => Set(ref _all, value);
    }

    /// <summary>The snapshot to restore.</summary>
    public DataSnapshot? Chosen
    {
        get => _chosen;
        set => Set(ref _chosen, value);
    }

    /// <summary>What the row says: how many there are and where.</summary>
    public string Described => All.Count == 0 ? "None taken yet." : $"{All.Count} kept in {_snapshots.Folder}";

    /// <summary>Restores the chosen snapshot after asking, then restarts.</summary>
    public ICommand RestoreCommand { get; }

    /// <summary>Reads the list again, as Options opens.</summary>
    public void Load()
    {
        All = _snapshots.List();
        Chosen = All.FirstOrDefault();
        Raise(nameof(Described));
    }

    private void Restore()
    {
        if (Chosen is not { } chosen
            || !_confirm("Restore from snapshot?",
                $"Theseus restarts and puts the data folder back as it was {chosen.Label}. Everything since is replaced, though the folder as it is now is kept as a snapshot first.",
                "_Restore and restart"))
        {
            return;
        }

        _snapshots.RequestRestore(chosen);
        _restart();
    }
}
