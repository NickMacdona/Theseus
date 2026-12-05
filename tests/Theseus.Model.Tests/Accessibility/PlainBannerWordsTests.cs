using System.Text.RegularExpressions;
using System.Xml.Linq;
using Theseus.Model.Breakers;
using Theseus.Model.Domain;
using Theseus.Model.Running;
using Theseus.Model.Settings;
using Theseus.Tests.Architecture;
using static Theseus.Tests.Running.RunRecords;

namespace Theseus.Tests.Accessibility;

/// <summary>What the owner reads says what happened and what to do, in his words: no internal terms and no plan codes.</summary>
[TestFixture]
public partial class PlainBannerWordsTests
{
    private static readonly HashSet<string> ShownAttributes = new(StringComparer.Ordinal)
    {
        "Header", "ToolTip", "Text", "Content", "AutomationProperties.HelpText", "AutomationProperties.Name",
    };

    [GeneratedRegex(@"\b(breakers?|tripped|grace)\b", RegexOptions.IgnoreCase)]
    private static partial Regex InternalWords();

    [GeneratedRegex(@"\b[A-Z]{1,2}\d{1,3}\b|\b\d+\.\d+[a-z]?\b")]
    private static partial Regex Codes();

    [Test]
    public void EveryPauseAfterFailingRuns_IsSaidPlainly()
    {
        RunRecord[] crashes = [Run(outcome: RunOutcome.Crashed, ended: Noon.AddMinutes(1)), Run(outcome: RunOutcome.Crashed, ended: Noon.AddMinutes(2)),
            Run(outcome: RunOutcome.Crashed, ended: Noon.AddMinutes(3), error: "boom")];
        RunRecord[] sameError = [.. Enumerable.Range(1, 3).Select(minute => Run(ended: Noon.AddMinutes(minute), progress: false, error: "boom"))];
        RunRecord[] noProgress = [.. Enumerable.Range(1, 3).Select(minute => Run(ended: Noon.AddMinutes(minute), progress: false))];
        RunRecord[] overTime = [Run(outcome: RunOutcome.OverTime, ended: Noon)];

        List<string> said = [.. new[] { crashes, sameError, noProgress, overTime }
            .Select(runs => BreakerJudge.After(runs, BreakerSettings.Default, Noon))
            .Select(trip => trip!.Said)];

        Assert.That(said, Has.Count.EqualTo(4));
        Assert.That(said.Where(IsNotPlain), Is.Empty);
    }

    [Test]
    public void TheHeadlessLimits_AreExplainedPlainly()
    {
        Assert.That(HeadlessLimitSettings.All.SelectMany(setting => new[] { setting.Label, setting.Explanation }).Where(text => InternalWords().IsMatch(text)),
            Is.Empty);
    }

    [Test]
    public void NoMenuButtonOrTooltip_UsesAnInternalWord()
    {
        string root = new SourceTree().App;
        List<string> found = [.. Directory.EnumerateFiles(root, "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                           && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(path => XDocument.Load(path, LoadOptions.SetLineInfo).Descendants().SelectMany(element => element.Attributes())
                .Where(attribute => ShownAttributes.Contains(attribute.Name.LocalName) && !attribute.Value.StartsWith('{')
                                    && InternalWords().IsMatch(attribute.Value))
                .Select(attribute => $"{Path.GetFileName(path)}: {attribute.Value}"))];

        Assert.That(found, Is.Empty, Environment.NewLine + string.Join(Environment.NewLine, found));
    }

    private static bool IsNotPlain(string text) => InternalWords().IsMatch(text) || Codes().IsMatch(text);
}
