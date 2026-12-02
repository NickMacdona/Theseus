namespace Theseus.Tests.Performance;

/// <summary>
/// The files and folders a measurement reads: the synthetic fixture's, or those of a copy of a real data folder. Never
/// the live folder: a measurement may write to what it is given.
/// </summary>
internal sealed record DataFolderPaths(
    string Root,
    string Plans,
    string Board,
    string Settings,
    string Projects,
    string Runs,
    string Ledger,
    string Work,
    string Locks)
{
    /// <summary>The paths inside a data folder laid out as Theseus lays out its own, with plans and projects where given.</summary>
    public static DataFolderPaths In(string root, string plans, string projects) => new(
        root,
        plans,
        Path.Combine(root, "board.json"),
        Path.Combine(root, "settings.json"),
        projects,
        Path.Combine(root, "runs.jsonl"),
        Path.Combine(root, "run-ledger.jsonl"),
        Path.Combine(root, "work.jsonl"),
        Path.Combine(root, "locks"));
}
