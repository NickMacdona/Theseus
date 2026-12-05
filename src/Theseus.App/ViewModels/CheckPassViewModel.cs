using System.Globalization;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>One pass of a step's review and tests in its Properties: what was checked, what was found, and the reviewer's words in full.</summary>
public sealed class CheckPassViewModel
{
    /// <summary>The pass, read against the step's whole history so a finding shows whether a later pass fixed it.</summary>
    public CheckPassViewModel(CheckHistory history, CheckPass pass)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(pass);

        string tests = $"{pass.Tests.Run.ToString("N0", CultureInfo.CurrentCulture)} run, {pass.Tests.Failed.ToString("N0", CultureInfo.CurrentCulture)} failed";
        Heading = $"Pass {pass.Pass}: {(pass.IsClean ? "nothing to fix" : "work to do")} · commit {Short(pass.Commit)} · tests {tests}";
        Findings =
        [
            .. pass.Review.Findings.Select(finding =>
                $"{finding.Id} ({Words(finding.Kind)}), {(history.IsFixed(pass.Pass, finding) ? "fixed" : "open")}: {finding.Text}"),
            .. pass.Tests.Scenarios.Select(scenario => $"Hidden scenario {scenario.Name}: {(scenario.Passed ? "passed" : $"failed, {scenario.Reason}")}"),
            .. pass.Tests.Failed > 0 ? [$"Failing tests: {pass.Tests.Failures}"] : Array.Empty<string>(),
        ];
        Comments = pass.Review.Comments;
    }

    /// <summary>"Pass 2: work to do · commit 1a2b3c4 · tests 410 run, 0 failed".</summary>
    public string Heading { get; }

    /// <summary>Each finding with its kind and whether it is fixed, then each hidden scenario's verdict and any failing tests.</summary>
    public IReadOnlyList<string> Findings { get; }

    /// <summary>The reviewer's comments, in full.</summary>
    public string Comments { get; }

    /// <summary>Whether the reviewer wrote comments.</summary>
    public bool HasComments => Comments.Length > 0;

    private static string Words(FindingKind kind) => kind switch
    {
        FindingKind.ClassSize => "class size",
        FindingKind.PartialClass => "partial class",
        FindingKind.ExtraComment => "comment not needed",
        FindingKind.CommentDrift => "comment disagrees with the code",
        FindingKind.Diagram => "diagram disagrees with the text or the code",
        FindingKind.CodingRule => "coding rule",
        _ => kind.ToString().ToLowerInvariant(),
    };

    private static string Short(string commit) => commit.Length > 7 ? commit[..7] : commit;
}
