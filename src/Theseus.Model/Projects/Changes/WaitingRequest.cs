namespace Theseus.Model.Projects;

/// <summary>Whom a criterion is asked to wait on, and for what.</summary>
public sealed record WaitingRequest
{
    /// <summary>Reads a request as it was given.</summary>
    /// <param name="who"><c>owner</c>, <c>work</c>, <c>none</c> in any case, or the name of whoever else.</param>
    /// <param name="what">What work it waits for.</param>
    /// <param name="question">For a person, the question asked.</param>
    /// <param name="options">For a person, the answers offered; blank ones are dropped.</param>
    public WaitingRequest(string? who, string? what, string? question = null, IReadOnlyList<string>? options = null)
    {
        string? named = who?.Trim();
        Who = named?.ToLowerInvariant() is "owner" or "work" or "none" ? named.ToLowerInvariant() : named;
        What = string.IsNullOrWhiteSpace(what) ? null : what.Trim();
        Question = string.IsNullOrWhiteSpace(question) ? null : question.Trim();
        Options = [.. (options ?? []).Select(option => option.Trim()).Where(option => option.Length > 0)];
    }

    /// <summary><c>owner</c>, <c>work</c>, <c>none</c>, or the name of whoever else; null when none was given.</summary>
    public string? Who { get; }

    /// <summary>What work it waits for.</summary>
    public string? What { get; }

    /// <summary>The question asked of a person.</summary>
    public string? Question { get; }

    /// <summary>The answers offered.</summary>
    public IReadOnlyList<string> Options { get; }

    /// <summary>
    /// Whether a person can be asked it in the file: a question ending in "?", with <see cref="WaitingAsk.FewestOptions"/>
    /// to <see cref="WaitingAsk.MostOptions"/> answers, none of which, nor the question, holds what the file's grammar uses
    /// to split them.
    /// </summary>
    public bool IsAskable =>
        Question is not null && Question.EndsWith('?') && Question.IndexOfAny(['[', ']', '|']) < 0
        && Options.Count is >= WaitingAsk.FewestOptions and <= WaitingAsk.MostOptions
        && Options.All(option => option.IndexOfAny(['|', '[', ']', ';']) < 0);

    /// <summary>Whether it waits on a person: the owner or someone named.</summary>
    public bool IsOnAPerson => Who is not ("work" or "none");
}
