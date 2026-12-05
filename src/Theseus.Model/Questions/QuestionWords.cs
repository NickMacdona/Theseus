namespace Theseus.Model.Questions;

/// <summary>
/// How a question reads wherever it shows, from one place so the card, Waits for you and the piece say the same thing
/// (1.1f's principle, one list). A guess says it is one, because the hook can be wrong.
/// </summary>
public static class QuestionWords
{
    /// <summary>The card's status line: "Asks: …", or "Probably asking you something: …".</summary>
    public static string Card(OwnerQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        if (!question.IsOpen)
        {
            return $"You answered \"{question.Answer}\" on the board: answered, waiting to be delivered";
        }

        return question.IsGuess ? $"Probably asking you something: {question.Text}" : $"Asks: {question.Text}";
    }

    /// <summary>A line naming who asks: "W7 asks: …", or "W7 is probably asking you something: …".</summary>
    public static string Named(string who, OwnerQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        if (!question.IsOpen)
        {
            return $"{who}: answered, waiting to be delivered";
        }

        return question.IsGuess ? $"{who} is probably asking you something: {question.Text}" : $"{who} asks: {question.Text}";
    }

    /// <summary>Who acts next, on the piece in the project view.</summary>
    public static string WhoActs(OwnerQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        if (!question.IsOpen)
        {
            return "Nobody: your answer is given to it when it next takes a turn.";
        }

        return question.IsGuess
            ? "You, probably: answer it in its tab if it asks."
            : "You; it does nothing until you answer it, here or in its tab.";
    }

    /// <summary>The card's tooltip: the question, its options and why, each on a line.</summary>
    public static string Detail(OwnerQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        List<string> lines = new List<string> { Card(question) };

        if (question.Options.Count > 0)
        {
            lines.Add($"Options: {string.Join(" · ", question.Options)}");
        }

        if (!string.IsNullOrWhiteSpace(question.Why))
        {
            lines.Add($"Why: {question.Why}");
        }

        if (question.IsGuess)
        {
            lines.Add("Guessed from the end of its last turn: it did not ask with the question tool.");
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>The card's status line for a prompt: "Needs your permission to use Bash".</summary>
    public static string Card(PermissionPrompt prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);

        return Said(prompt) is { } said ? $"{char.ToUpperInvariant(said[0])}{said[1..]}" : $"Waits for you: {prompt.Text}";
    }

    /// <summary>A line naming who is stopped: "W7 needs your permission to use Bash".</summary>
    public static string Named(string who, PermissionPrompt prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);

        return Said(prompt) is { } said ? $"{who} {said}" : $"{who} waits for you: {prompt.Text}";
    }

    /// <summary>What a session stopped at a prompt is held by, as a sentence: "It needs your permission to use Bash."</summary>
    public static string Holding(PermissionPrompt prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);

        return Said(prompt) is { } said ? $"It {said}." : $"It is stopped at a prompt: {prompt.Text}";
    }

    /// <summary>The card's tooltip for a prompt.</summary>
    public static string Detail(PermissionPrompt prompt) =>
        $"{Card(prompt)}{Environment.NewLine}Stopped at a prompt in its tab; it does nothing until you answer it there.";

    /// <summary>
    /// The line for a session waiting on the owner, whatever is known of why: a prompt it is stopped at first, as the
    /// thing holding it now, then a question it asked, else only that it waits.
    /// </summary>
    public static string Named(string who, PermissionPrompt? prompt, OwnerQuestion? question) =>
        prompt is not null ? Named(who, prompt) : question is not null ? Named(who, question) : $"{who} is waiting for your input";

    // Claude Code words its prompts about itself: "Claude needs your permission to use Bash".
    private static string? Said(PermissionPrompt prompt) =>
        prompt.Text.StartsWith("Claude ", StringComparison.Ordinal) && prompt.Text.Length > "Claude ".Length
            ? prompt.Text["Claude ".Length..]
            : null;
}
