using Theseus.Tests.Architecture;

namespace Theseus.Tests.Conventions;

/// <summary>A state retired from the model is said nowhere a user or a session reads it.</summary>
[TestFixture]
public class RetiredStateWordsTests
{
    [TestCase("not yet checked")]
    [TestCase("criteria not ticked")]
    public void ARetiredStateWord_AppearsNowhereInTheSource(string words)
    {
        string source = Path.Combine(new SourceTree().Root, "src");
        string[] saying = [.. Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".xaml", StringComparison.Ordinal))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(file => File.ReadAllText(file).Contains(words, StringComparison.OrdinalIgnoreCase))
            .Select(file => Path.GetRelativePath(source, file))];

        Assert.That(saying, Is.Empty);
    }
}
