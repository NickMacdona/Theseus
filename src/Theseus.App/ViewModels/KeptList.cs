namespace Theseus.App.ViewModels;

/// <summary>
/// Which list a refreshed view model shows: the one it has when the new one holds the same items, so the view keeps the
/// controls it drew for them, their focus included; the new one otherwise.
/// </summary>
internal sealed class KeptList
{
    /// <summary>The old list when it holds the very same items in the same order, else the new one.</summary>
    public IReadOnlyList<T> Of<T>(IReadOnlyList<T> old, IReadOnlyList<T> fresh) where T : class =>
        old.Count == fresh.Count && old.Zip(fresh).All(pair => ReferenceEquals(pair.First, pair.Second)) ? old : fresh;

    /// <summary>
    /// The old buttons when they show as the new ones do, each taking the new one's behaviour, else the new buttons.
    /// </summary>
    public IReadOnlyList<PieceActionViewModel> Of(IReadOnlyList<PieceActionViewModel> old, IReadOnlyList<PieceActionViewModel> fresh)
    {
        if (old.Count != fresh.Count || old.Zip(fresh).Any(pair => !pair.First.ShowsSameAs(pair.Second)))
        {
            return fresh;
        }

        foreach ((PieceActionViewModel kept, PieceActionViewModel next) in old.Zip(fresh))
        {
            kept.TakeRunOf(next);
        }

        return old;
    }
}
