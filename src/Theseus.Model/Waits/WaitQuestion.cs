namespace Theseus.Model.Waits;

/// <summary>
/// A wait as a question a colleague understands with no context: what is asked, why it matters, and its answers
/// (1.6b). A wait with no answer is never shown.
/// </summary>
/// <param name="Question">What is asked, in one sentence.</param>
/// <param name="Why">What it holds up, and since when where known.</param>
/// <param name="Answers">Its answers, at least one.</param>
public sealed record WaitQuestion(string Question, string Why, IReadOnlyList<WaitAnswer> Answers);
