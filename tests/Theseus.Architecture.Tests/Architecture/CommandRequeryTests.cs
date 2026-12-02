namespace Theseus.Tests.Architecture;

/// <summary>
/// No command hangs on WPF's requery, which re-asks every command on every key press and mouse move: a command says
/// by itself when its answer may have changed (Nigel, 2026-12-01).
/// </summary>
public sealed class CommandRequeryTests
{
    private readonly SourceTree _source = new();

    [Test]
    public void NoCode_UsesWpfsRequery()
    {
        IEnumerable<string> offenders = _source.Projects
            .SelectMany(project => new ProjectSources(project).Files)
            .Where(file => file.Code.Contains("RequerySuggested", StringComparison.Ordinal))
            .Select(file => file.RelativePath);

        Assert.That(offenders, Is.Empty, "Use a command from Theseus.ViewModels.Primitives, and raise it when its inputs change");
    }
}
