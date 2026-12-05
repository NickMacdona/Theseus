using Theseus.App.ViewModels;
using Theseus.Model.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>A pass of review and tests in a step's Properties, each finding shown with its kind in words.</summary>
[TestFixture]
public class CheckPassViewModelTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public void ADiagramFinding_IsShownAsADiagramThatDisagrees_BesideTheOtherKinds()
    {
        CheckFinding finding = new CheckFinding("1.1", FindingKind.Diagram, "spec.md: the sequence shows Theseus accepting the report; the text says the user does.");
        CheckPass pass = new CheckPass(
            1,
            new ReviewHalf("review", "abc1234", [finding], [], string.Empty, At),
            new TestsHalf("tests", "abc1234", 410, 0, string.Empty, [], At));

        CheckPassViewModel view = new CheckPassViewModel(new CheckHistory([pass]), pass);

        Assert.That(view.Findings.Single(), Does.StartWith("1.1 (diagram disagrees with the text or the code), open: spec.md"));
    }
}
