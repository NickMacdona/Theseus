namespace Theseus.Tests.Architecture;

/// <summary>
/// Each number in Ratchets.txt may only go down. A change that raises one fails; a change that lowers one fails too
/// until the same commit lowers the baseline, so the file always says where the code is and the gain cannot be lost.
/// </summary>
public sealed class RatchetTests
{
    private readonly SourceTree _source = new();

    [Test]
    public void EveryMeasure_StaysAtItsBaseline_AndABaselineFollowsItDown()
    {
        IReadOnlyDictionary<string, int> today = new RatchetMeasures(_source).Counts;
        IReadOnlyDictionary<string, int> baseline = Baseline();
        List<string> problems = [];

        foreach ((string name, int count) in today)
        {
            if (!baseline.TryGetValue(name, out int allowed))
            {
                problems.Add($"'{name}' is measured but has no baseline: add '{name} = {count}'");
            }
            else if (count > allowed)
            {
                problems.Add($"'{name}' went up from {allowed} to {count}");
            }
            else if (count < allowed)
            {
                problems.Add($"'{name}' came down from {allowed} to {count}: lower its baseline to {count} in this commit");
            }
        }

        problems.AddRange(baseline.Keys.Where(name => !today.ContainsKey(name))
            .Select(name => $"'{name}' has a baseline but is no longer measured: remove it"));

        Assert.That(problems, Is.Empty, "Ratchets.txt");
    }

    [Test]
    public void TheMeasures_CountTheCodeAndNotItsComments()
    {
        string root = Path.Combine(Path.GetTempPath(), "theseus-ratchet-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(Path.Combine(root, "src", "Sample"));
        Directory.CreateDirectory(Path.Combine(root, "src", Path.GetFileName(_source.Core)));
        File.WriteAllText(Path.Combine(root, "Theseus.slnx"), "<Solution />");

        try
        {
            string file = Path.Combine(root, "src", "Sample", "Sample.cs");

            File.WriteAllText(file, """
                // Process.Start("x") and Refresh() in a comment count for nothing.
                /// <summary>Calls <see cref="Refresh()"/>.</summary>
                public static class Sample
                {
                    private static int _count;
                    public static string Mode { get; set; } = "a";
                    public static string Shown { get; } = "b";
                    public static readonly int Fixed = 1;
                    public static int Next() => _count++;
                    internal static string Upper(this string text) => text.ToUpperInvariant();
                    private static void Hidden() { }
                    public static void Open() { Process.Start("https://example.com/a//b"); Refresh(); }
                    private static void Refresh() { }
                }
                """);

            CSharpCode code = new(file, "Sample.cs");
            IReadOnlyDictionary<string, int> counts = new RatchetMeasures(new SourceTree(root)).Counts;

            Assert.Multiple(() =>
            {
                Assert.That(code.Code, Does.Not.Contain("count for nothing"));
                Assert.That(code.Code, Does.Contain("https://example.com/a//b"), "a // inside a string is not a comment");
                Assert.That(code.Code.Split('\n'), Has.Length.EqualTo(code.Text.Split('\n').Length));
                Assert.That(counts["static classes hiding a dependency, Sample"], Is.EqualTo(1), "it starts a process");
                Assert.That(counts["static classes, other, Sample"], Is.Zero);
                Assert.That(counts["non-private static methods, Sample"], Is.EqualTo(3), "Next, Upper and Open");
                Assert.That(counts["static mutable fields and settable properties, Sample"], Is.EqualTo(2), "_count and Mode; Fixed and Shown are read-only");
                Assert.That(counts["extension methods, Sample"], Is.EqualTo(1));
                Assert.That(counts["Refresh() call sites"], Is.EqualTo(1), "the call, not the declaration or the comments");
                Assert.That(counts["Process.Start calls"], Is.EqualTo(1));
            });
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test, Explicit("Prints today's measures, for writing a baseline or a report by hand.")]
    public void PrintTodaysMeasures()
    {
        foreach ((string name, int count) in new RatchetMeasures(_source).Counts)
        {
            TestContext.Out.WriteLine($"{name} = {count}");
        }
    }

    private Dictionary<string, int> Baseline()
    {
        Dictionary<string, int> baseline = new(StringComparer.Ordinal);

        foreach (string line in File.ReadAllLines(Path.Combine(_source.TestProject("Theseus.Architecture.Tests"), "Architecture", "Ratchets.txt")))
        {
            string trimmed = line.Trim();

            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            int equals = trimmed.LastIndexOf('=');

            baseline[trimmed[..equals].Trim()] = int.Parse(trimmed[(equals + 1)..].Trim(), System.Globalization.CultureInfo.InvariantCulture);
        }

        return baseline;
    }
}
