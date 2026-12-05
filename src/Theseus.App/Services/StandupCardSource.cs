using Theseus.Model.Domain;
using Theseus.Model.Repos;

namespace Theseus.App.Services;

/// <summary>A card as the board shows it when the standup is asked for, taken on the board's thread.</summary>
/// <param name="Workstream">The card.</param>
/// <param name="Repos">Its repos and their branches, or null to have them read off the board's thread.</param>
/// <param name="StatusRows">Its pull request and CI rows, as its status drop-down shows them: text, link, and text with title.</param>
/// <param name="State">Running, idle, stopped, paused or archived, as the board says; null when it never ran.</param>
/// <param name="Stage">The stage the project view shows for its piece, or null.</param>
/// <param name="Question">The question it waits on the owner for, or null.</param>
public sealed record StandupCardSource(
    Workstream Workstream,
    IReadOnlyList<CardRepo>? Repos,
    IReadOnlyList<(string Text, string? Url, string Detail)> StatusRows,
    string? State,
    string? Stage,
    string? Question);
