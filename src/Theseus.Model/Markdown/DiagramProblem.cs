using System.Globalization;

namespace Theseus.Model.Markdown;

/// <summary>Why a diagram does not draw, in plain words, with the parser's own message.</summary>
/// <param name="Line">The diagram's line, from 1, where the parser stopped.</param>
/// <param name="Reason">What is wrong there, in plain words.</param>
/// <param name="ParserMessage">Mermaid's message, as it gave it.</param>
public sealed record DiagramProblem(int Line, string Reason, string ParserMessage)
{
    /// <summary>The line shown under the diagram's code.</summary>
    public string Sentence => string.Create(CultureInfo.InvariantCulture, $"This diagram does not draw: line {Line}, {Reason}.");
}
