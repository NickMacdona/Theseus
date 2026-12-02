namespace Theseus.Model.Projects;

/// <summary>
/// Check it now on a built piece (Nigel, 2026-11-28: "how do I force the check to happen"): whatever the next step of its
/// independent check is, and the plain sentence that says what was done, or the one reason it cannot be.
/// </summary>
/// <param name="Kind">What to do.</param>
/// <param name="Sentence">What it did, what it asks, or why nothing can be done.</param>
public sealed record CheckNowStep(CheckNowKind Kind, string Sentence)
{
    /// <summary>The next step for one piece.</summary>
    /// <param name="piece">The piece's title.</param>
    /// <param name="project">The project's title.</param>
    /// <param name="facts">Where its check stands.</param>
    public static CheckNowStep For(string piece, string project, CheckNowFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var writer = $"the session that writes the independent test cases for {project}";

        if (facts.ProjectStopped)
        {
            return new(CheckNowKind.Cannot, $"{project} is stopped, so Theseus starts no checks for it. Start the project with ▶ on its card first.");
        }

        if (facts.CheckRunning)
        {
            return new(CheckNowKind.Underway, $"The independent check of {piece} is already running.");
        }

        if (facts.IsNamed)
        {
            return facts.WhyNot is { } why
                ? new(CheckNowKind.Cannot, $"The independent check of {piece} cannot start: {Lower(why)}.")
                : new(CheckNowKind.StartCheck, $"Started the independent check of {piece}.");
        }

        if (facts.WhyNoWriter is { } noWriter)
        {
            return new(CheckNowKind.Cannot, $"No test case names {piece} yet, and {writer} cannot run: {Lower(noWriter)}.");
        }

        if (facts.WriterRunning)
        {
            return new(CheckNowKind.Underway,
                $"{Upper(writer)} is writing now. The check of {piece} starts by itself once a test case names it.");
        }

        if (!facts.WriterStands)
        {
            return new(CheckNowKind.MakeWriter,
                $"No test case names {piece} yet, so Theseus made and started {writer}. The check starts by itself once one names it.");
        }

        return facts.WriterHeld
            ? new(CheckNowKind.AskToStartWriter, $"No test case names {piece} yet, and {writer} {facts.WriterHold ?? "is paused"}. Start it now?")
            : new(CheckNowKind.StartWriter,
                $"No test case names {piece} yet, so Theseus started {writer}. The check starts by itself once one names it.");
    }

    private static string Lower(string text) => (text.Length > 0 ? char.ToLowerInvariant(text[0]) + text[1..] : text).TrimEnd('.');

    private static string Upper(string text) => text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;
}
