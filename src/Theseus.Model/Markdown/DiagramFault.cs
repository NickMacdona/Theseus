using System.Globalization;

namespace Theseus.Model.Markdown;

/// <summary>A diagram in a document that does not draw.</summary>
/// <param name="Line">The document's line, from 1, where the diagram's opening fence is.</param>
/// <param name="Problem">Why it does not draw.</param>
public sealed record DiagramFault(int Line, DiagramProblem Problem)
{
    /// <summary>The document's line, from 1, where the parser stopped.</summary>
    public int FaultLine => Line + Problem.Line;

    /// <summary>What a session or the user is told.</summary>
    public string Sentence => string.Create(CultureInfo.InvariantCulture,
        $"The diagram at line {Line} does not draw: line {FaultLine}, {Problem.Reason} ({FirstLineOf(Problem.ParserMessage)}).");

    private static string FirstLineOf(string message) => message.Split('\n')[0].Trim().TrimEnd(':');
}
