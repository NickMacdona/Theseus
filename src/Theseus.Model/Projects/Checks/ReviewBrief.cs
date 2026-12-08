namespace Theseus.Model.Projects;

/// <summary>
/// The fixed brief of a coding step's Review card for one pass. Whatever the step's own brief, every review covers the
/// readability checks, each with its own kind, so they can be counted.
/// </summary>
/// <param name="Step">The step's title.</param>
/// <param name="RecordsFolder">The step's folder in the project home, where its brief and spec are.</param>
/// <param name="BaseBranch">The branch the step's branch was made from, or empty when the project names none.</param>
/// <param name="Pass">The pass's number.</param>
/// <param name="Open">The earlier findings not yet seen fixed, which this pass looks at again.</param>
public sealed record ReviewBrief(string Step, string RecordsFolder, string BaseBranch, int Pass, IReadOnlyList<CheckFinding> Open)
{
    /// <summary>The brief's text.</summary>
    public string Text => string.Join(Environment.NewLine,
    [
        $"You review the change made by {Step}, pass {Pass}. You did not write it, and you change nothing: you only read and report.",
        string.Empty,
        $"Its brief and spec are in {RecordsFolder}. Read the repo's AGENTS.md and the reviewer rubric it names.",
        BaseBranch.Length == 0
            ? "Review the diff of this branch against the branch it was made from (git merge-base with it)."
            : $"Review the diff of this branch against {BaseBranch} (git diff $(git merge-base HEAD origin/{BaseBranch})).",
        "Check it against the brief, the spec, the rubric and the method's coding rules, given in full below. Whatever the brief says, also check every changed file for:",
        "- clear names and structure (kind Naming);",
        "- small classes and methods (kind ClassSize);",
        "- no class split into partial files to make it shorter (kind PartialClass);",
        "- minimal comments, saying only what the code cannot (kind ExtraComment);",
        "- any comment that disagrees with the code, restates it, or records history, a decision or a plan (kind CommentDrift);",
        "- any other breach of the coding rules below, naming the rule (kind CodingRule).",
        "Also check each diagram in a changed document, and in the step's spec and report, against their text and the code (kind Diagram).",
        "Other kinds: Correctness, Design, Tests, Security, Performance, Other.",
        .. OpenLines(),
        string.Empty,
        "When done, call record_review once, with: the commit you reviewed (git rev-parse HEAD); each finding with its kind and "
        + "a comment that says where and what to change; the ids of earlier findings you saw fixed; and your comments in full. "
        + "Report only what must change; no finding means the change is ready. Then stop.",
        string.Empty,
        "The method's coding rules, which every change keeps:",
        string.Empty,
        new CodingRules().Text,
    ]);

    private IEnumerable<string> OpenLines()
    {
        if (Open.Count == 0)
        {
            return [];
        }

        return
        [
            string.Empty,
            "Earlier passes found these. For each, put its id in fixed if it is fixed; if it still stands, raise it again as a finding:",
            .. Open.Select(finding => $"- {finding.Id} ({finding.Kind}): {finding.Text}"),
        ];
    }
}
