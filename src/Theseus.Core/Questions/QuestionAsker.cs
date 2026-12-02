namespace Theseus.Core.Questions;

/// <summary>
/// The card that asked a question and the project it is in, shown beside the question wherever it is shown (Nigel,
/// 2026-12-02: "I cant see them anywhere on any card").
/// </summary>
/// <param name="CardKey">The asking card's key.</param>
/// <param name="CardTitle">The asking card's title.</param>
/// <param name="Project">The project's name, which opens it.</param>
/// <param name="ProjectTitle">The project's title.</param>
public sealed record QuestionAsker(string CardKey, string CardTitle, string Project, string ProjectTitle)
{
    /// <summary>Who asked, in plain words: "Asked by Verifier of 2.1, in the project Worktree fixture".</summary>
    public string Line => $"Asked by {CardTitle}, in the project {ProjectTitle}";
}
