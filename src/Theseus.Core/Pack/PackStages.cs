using System.Text.RegularExpressions;
using Theseus.Core.Domain;

namespace Theseus.Core.Pack;

public sealed partial class PackStages : IPackStages
{
    public PackStages(PackBinding pack)
    {
        ArgumentNullException.ThrowIfNull(pack);

        All = pack is PackBinding.Loaded loaded
            ? [.. loaded.Manifest.Stages.Select(stage => Resolve(loaded.Manifest.Root, stage))]
            : [];
    }

    public IReadOnlyList<StageFacts> All { get; }

    public StageFacts? StageFor(string? laneName) =>
        All.FirstOrDefault(stage => BoardLanes.Same(stage.Name, laneName));

    /// <summary>The stages no lane of the board matches, in the pack's order.</summary>
    public IReadOnlyList<string> Unmatched(IReadOnlyList<string> lanes)
    {
        ArgumentNullException.ThrowIfNull(lanes);

        return [.. All.Where(stage => !lanes.Any(lane => BoardLanes.Same(lane, stage.Name))).Select(stage => stage.Name)];
    }

    /// <summary>
    /// The loader keeps facts as written. A value that names something in the pack - it has a
    /// separator, or a file or folder of that name is at the root - becomes a full path; a link or a
    /// plain word is left alone.
    /// </summary>
    public static string ResolveFact(string root, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(value);

        if (Uri().IsMatch(value) || value.Length == 0)
        {
            return value;
        }

        string candidate = Path.Combine(root, value);
        bool namesAPath = value.Contains('/') || value.Contains('\\') || File.Exists(candidate) || Directory.Exists(candidate);

        return namesAPath ? Path.GetFullPath(candidate) : value;
    }

    private static StageFacts Resolve(string root, PackStage stage) =>
        new(stage.Name, stage.HoldsLocks,
            [.. stage.Facts.Select(fact => new KeyValuePair<string, string>(fact.Key, ResolveFact(root, fact.Value)))]);

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9+.-]+://", RegexOptions.CultureInvariant)]
    private static partial Regex Uri();
}
