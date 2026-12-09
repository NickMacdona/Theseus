using System.Text.Json.Serialization;

namespace Theseus.Core.Streams;

/// <summary>
/// A card's stream, kept in its card data section <see cref="Section"/>. Another feature reads this
/// section with a record of its own, so the names <c>branch</c>, <c>repos</c>, <c>name</c>,
/// <c>remoteUrl</c> and <c>worktree</c> and their meanings must not change. Properties may be added.
/// </summary>
public sealed record CardStream(
    [property: JsonPropertyName("branch")] string Branch,
    [property: JsonPropertyName("repos")] IReadOnlyList<StreamRepo> Repos)
{
    public const string Section = "stream";

    /// <summary>
    /// Set only when the stream was made for a card with no session of its own yet: its sessions then
    /// start in this worktree. Claude Code files a session's transcript by the folder it started in,
    /// so once a session has run, the folder must not change or the session cannot be resumed.
    /// </summary>
    [JsonPropertyName("workingDirectory")]
    public string? WorkingDirectory { get; init; }

    public bool Lists(string worktree) =>
        Repos.Any(repo => StreamPaths.Same(repo.Worktree, worktree));
}

/// <param name="Name">The repository's folder name under the clones folder.</param>
/// <param name="RemoteUrl">The clone's origin, or null when it has none.</param>
/// <param name="Worktree">The full path of the card's worktree of this repository.</param>
public sealed record StreamRepo(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("remoteUrl")] string? RemoteUrl,
    [property: JsonPropertyName("worktree")] string Worktree);
