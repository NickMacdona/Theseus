namespace Theseus.Model.Reporting.Time;

/// <summary>A stretch in which one card was on one Jira issue.</summary>
/// <param name="Start">When the issue was started.</param>
/// <param name="End">When the card stopped or moved to another.</param>
/// <param name="Issue">The issue.</param>
public sealed record IssueSpan(DateTimeOffset Start, DateTimeOffset End, string Issue);
