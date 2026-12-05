using Theseus.App.Services;
using Theseus.Model.Markdown;
using Theseus.Model.Mcp;

namespace Theseus.Tests.Mcp;

/// <summary>gates() with the spec's diagrams checked: it names one that does not draw, and the user can still accept.</summary>
[TestFixture]
public class DiagramCheckedSpecGatesTests
{
    private const string Spec = "# Spec\n\nThe flow:\n\n```mermaid\nflowchart TB\n  A -->\n```\n";

    [Test]
    public void ASpecWithADiagramThatDoesNotDraw_IsNamedInItsGate_AndTheUserCanStillAccept()
    {
        DiagramCheckedSpecGates gates = new(new Board(), _ => Spec, new DiagramCheck(new Broken(), () => new DiagramStyle(DiagramTheme.Light, 1)));

        Assert.That(gates.Gates("card"), Does.StartWith("Spec v2 waits for the user." + Environment.NewLine + "In the spec: The diagram at line 5 does not draw: line 7,")
            .And.EndWith("The user can still accept it."));
    }

    [Test]
    public void ACardWithNoSpec_HasItsGateUnchanged()
    {
        DiagramCheckedSpecGates gates = new(new Board(), _ => null, new DiagramCheck(new Broken(), () => new DiagramStyle(DiagramTheme.Light, 1)));

        Assert.That(gates.Gates("card"), Is.EqualTo("Spec v2 waits for the user."));
    }

    private sealed class Board : ISpecGates
    {
        public string Gates(string callerKey) => "Spec v2 waits for the user.";

        public string? ReportAcceptance(string callerKey, string slug, string version, string ownerWords) => null;
    }

    private sealed class Broken : IDiagramDrawing
    {
        public Task<IReadOnlyList<DiagramDrawing>> DrawAsync(IReadOnlyList<string> diagrams, DiagramStyle style, CancellationToken cancellation) =>
            Task.FromResult<IReadOnlyList<DiagramDrawing>>([.. diagrams.Select(_ => new DiagramDrawing { Error = "Parse error on line 2:\n...A -->\n---^" })]);
    }
}
