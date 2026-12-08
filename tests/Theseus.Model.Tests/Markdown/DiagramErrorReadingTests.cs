using Theseus.Model.Markdown;

namespace Theseus.Tests.Markdown;

/// <summary>Mermaid's messages, read into plain words; the messages are Mermaid 12's own.</summary>
[TestFixture]
public class DiagramErrorReadingTests
{
    private readonly DiagramErrorReading _reading = new();

    [Test]
    public void AnArrowAtTheEnd_IsSaid_AsAnArrowWithNothingAfterIt_OnItsOwnLine()
    {
        DiagramProblem problem = _reading.Read("flowchart TB\n  A --> B\n  B -->",
            "Parse error on line 4:\n...B  A --> B  B -->\n--------------------^\nExpecting 'AMP', 'COLON', got 'EOF'");

        Assert.That(problem.Sentence, Is.EqualTo("This diagram does not draw: line 3, an arrow with nothing after it."));
    }

    [Test]
    public void AnUnknownFirstLine_IsSaid_AsNotAKindOfDiagram()
    {
        DiagramProblem problem = _reading.Read("nonsense here\n a", "No diagram type detected matching given configuration for text: nonsense here\n a");

        Assert.That((problem.Line, problem.Reason), Is.EqualTo((1, "the first line does not name a kind of diagram Mermaid knows")));
    }

    [Test]
    public void AnUnclosedBracket_IsSaid_AsNotClosed()
    {
        DiagramProblem problem = _reading.Read("flowchart TB\n  A[unclosed --> B",
            "Parse error on line 3:\n...  A[unclosed --> B\n---------------------^\nExpecting 'SQE', got '1'");

        Assert.That((problem.Line, problem.Reason), Is.EqualTo((2, "a bracket or quote that is not closed")));
    }

    [Test]
    public void ALineEndingEarly_WithNoArrow_IsSaid_AsEndingWhereMoreWasExpected()
    {
        DiagramProblem problem = _reading.Read("erDiagram\n  A ||--o{ B :",
            "Parse error on line 2:\n...agram  A ||--o{ B :\n----------------------^\nExpecting 'UNICODE_TEXT', 'ENTITY_NAME', 'WORD', got 'NEWLINE'");

        Assert.That((problem.Line, problem.Reason), Is.EqualTo((2, "the line ends where more was expected")));
    }

    [Test]
    public void AnyOtherMessage_KeepsTheParsersWords_BesideAPlainReason()
    {
        const string message = "Parse error on line 3:\n...participant A  A->>: hi\n----------------------^\nExpecting 'link', got 'TXT'";

        DiagramProblem problem = _reading.Read("sequenceDiagram\n  participant A\n  A->>: hi", message);

        Assert.That((problem.Line, problem.Reason, problem.ParserMessage),
            Is.EqualTo((3, "Mermaid cannot read what is written there", message)));
    }
}
