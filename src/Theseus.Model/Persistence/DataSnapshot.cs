namespace Theseus.Model.Persistence;

/// <summary>One zipped copy of the data folder, as Options lists it.</summary>
/// <param name="Path">The zip.</param>
/// <param name="TakenLocal">When it was taken, local time.</param>
/// <param name="Why">What it was taken before: "start-up", "update" or "restore".</param>
public sealed record DataSnapshot(string Path, DateTime TakenLocal, string Why)
{
    /// <summary>How Options shows it.</summary>
    public string Label => $"{TakenLocal:ddd d MMM yyyy, HH:mm:ss}, before {Why}";
}
