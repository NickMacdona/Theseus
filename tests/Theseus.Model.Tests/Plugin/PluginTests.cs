using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Plugin;

/// <summary>
/// The agentic-factory plugin, which carries the method to plain Claude Code on any OS.
/// The repo is its own marketplace and the plugin's root, so the hooks run the guards in tools/ and the skills read
/// method/ where they are: nothing is copied, and these tests hold the pieces together.
/// </summary>
[TestFixture]
public class PluginTests
{
    private static readonly string[] Stages = ["research", "spec", "plan", "implement", "verify", "review"];

    private static readonly string[] Commands = ["new-project", "new-workstream", "handoff", "report", "verifier", "check"];

    [Test]
    public void TheMarketplace_ListsThePluginFromTheRepoRoot()
    {
        using JsonDocument marketplace = Json(".claude-plugin", "marketplace.json");
        JsonElement plugin = marketplace.RootElement.GetProperty("plugins").EnumerateArray().Single();

        Assert.That(marketplace.RootElement.GetProperty("name").GetString(), Is.EqualTo("theseus"));
        Assert.That(plugin.GetProperty("name").GetString(), Is.EqualTo("agentic-factory"));
        Assert.That(plugin.GetProperty("source").GetString(), Is.EqualTo("./"));
    }

    [Test]
    public void EveryPathTheManifestAndHooksName_Exists()
    {
        using JsonDocument manifest = Json(".claude-plugin", "plugin.json");
        using JsonDocument hooks = Json("plugin", "hooks", "hooks.json");

        List<string> named = manifest.RootElement.GetProperty("skills").EnumerateArray().Select(skill => skill.GetString()!)
            .Append(manifest.RootElement.GetProperty("hooks").GetString()!)
            .Concat(Regex.Matches(hooks.RootElement.GetRawText(), @"\$\{CLAUDE_PLUGIN_ROOT\}/([^""]+)")
                .Select(match => match.Groups[1].Value))
            .ToList();

        Assert.That(named, Has.Count.GreaterThanOrEqualTo(5));
        Assert.That(named.Where(path => !File.Exists(Full(path)) && !Directory.Exists(Full(path))), Is.Empty);
    }

    [Test]
    public void TheGuards_RunOnEveryToolAndBlockWhenTheyCannotRun()
    {
        using JsonDocument hooks = Json("plugin", "hooks", "hooks.json");
        JsonElement guards = hooks.RootElement.GetProperty("hooks").GetProperty("PreToolUse").EnumerateArray().Single();
        List<JsonElement> commands = guards.GetProperty("hooks").EnumerateArray().ToList();

        Assert.That(guards.GetProperty("matcher").GetString(), Is.EqualTo("*"));
        Assert.That(commands.Select(hook => hook.GetProperty("args")[0].GetString()), Is.EquivalentTo(new[]
        {
            "${CLAUDE_PLUGIN_ROOT}/tools/guards/trunk-guard.js",
            "${CLAUDE_PLUGIN_ROOT}/tools/holdout/holdout-guard.js",
        }));
        Assert.That(commands.Select(hook => hook.GetProperty("onFailure").GetString()), Is.All.EqualTo("block"));
        Assert.That(commands.Select(hook => hook.GetProperty("command").GetString()), Is.All.EqualTo("node"));
    }

    [Test]
    public void EachStageAndCommand_HasASkillNamedForIt()
    {
        foreach (string? skill in Stages.Concat(Commands))
        {
            string text = File.ReadAllText(Full($"plugin/skills/{skill}/SKILL.md"));

            Assert.That(text, Does.StartWith("---"), skill);
            Assert.That(text, Does.Contain($"\nname: {skill}\n").Or.Contain($"\nname: {skill}\r\n"), skill);
            Assert.That(text, Does.Contain("\ndescription: ").Or.Contain("\r\ndescription: "), skill);
        }
    }

    [Test]
    public void EveryMethodFileASkillNames_Exists()
    {
        List<string> named = Directory.EnumerateFiles(Full("plugin/skills"), "SKILL.md", SearchOption.AllDirectories)
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"\$\{CLAUDE_PLUGIN_ROOT\}/([^`""\s]+)"))
            .Select(match => match.Groups[1].Value.TrimEnd('/', ')', '.', ','))
            .Distinct()
            .ToList();

        Assert.That(named, Is.Not.Empty);
        Assert.That(named.Where(path => !File.Exists(Full(path)) && !Directory.Exists(Full(path))), Is.Empty);
    }

    [Test]
    public void TheSessionRules_FitClaudeCodesLimitAndCarryEverySection()
    {
        string standing = Node("plugin/scripts/session-rules.js", string.Empty, "standing");
        string ladder = Node("plugin/scripts/session-rules.js", string.Empty, "ladder");

        Assert.That(standing.Length, Is.LessThan(10_000), "Claude Code caps each SessionStart hook's output at 10,000 characters");
        Assert.That(ladder.Length, Is.LessThan(10_000), "Claude Code caps each SessionStart hook's output at 10,000 characters");
        Assert.That(standing, Does.Contain("## Rules that hold everywhere"));
        Assert.That(standing, Does.Contain("## Branches, worktrees and merging"));
        Assert.That(standing, Does.Contain("Without the Theseus tools"));
        Assert.That(ladder, Does.Contain("## Working unattended: decide, record, or park"));
    }

    [Test]
    public void TheCodingRules_ArePrintedWhole_WithinClaudeCodesLimit()
    {
        string coding = Node("plugin/scripts/session-rules.js", string.Empty, "coding");
        string file = File.ReadAllText(Full("method/coding-rules.md")).ReplaceLineEndings();
        string firstRuleOnwards = file[file.IndexOf("## ", StringComparison.Ordinal)..].Trim();

        Assert.That(coding.Length, Is.LessThan(10_000), "Claude Code caps each SessionStart hook's output at 10,000 characters");
        Assert.That(coding, Does.StartWith("# The agentic factory method (method-v"));
        Assert.That(coding.ReplaceLineEndings(), Does.Contain(firstRuleOnwards));
    }

    [Test]
    public void TheSessionStartHooks_PrintEveryPart()
    {
        using JsonDocument hooks = Json("plugin", "hooks", "hooks.json");
        List<string?> parts = hooks.RootElement.GetProperty("hooks").GetProperty("SessionStart").EnumerateArray().Single()
            .GetProperty("hooks").EnumerateArray()
            .Select(hook => hook.GetProperty("args")[1].GetString())
            .ToList();

        Assert.That(parts, Is.EqualTo(new[] { "standing", "ladder", "coding" }));
    }

    [Test]
    public void TheSessionRules_LoseNoRuleOfTheirSections()
    {
        string readme = File.ReadAllText(Full("method/README.md"));
        string printed = Node("plugin/scripts/session-rules.js", string.Empty, "standing")
                      + Node("plugin/scripts/session-rules.js", string.Empty, "ladder");
        string[] headings = ["Rules that hold everywhere", "Branches, worktrees and merging", "Working unattended: decide, record, or park"];
        List<string> leads = headings
            .Select(heading => Regex.Match(readme, $@"\n## {Regex.Escape(heading)}\r?\n(.*?)(?=\n## |$)", RegexOptions.Singleline).Groups[1].Value)
            .SelectMany(body => Regex.Matches(body, @"\*\*[^*\r\n]+\*\*").Select(match => match.Value))
            .ToList();

        Assert.That(leads, Has.Count.GreaterThan(25));
        Assert.That(leads.Where(lead => !printed.Contains(lead, StringComparison.Ordinal)), Is.Empty);
    }

    [Test]
    public void TheSessionRules_LeaveOutWhereARuleCameFrom()
    {
        string printed = Node("plugin/scripts/session-rules.js", string.Empty, "standing")
                      + Node("plugin/scripts/session-rules.js", string.Empty, "ladder");

        Assert.That(printed, Does.Not.Match(@"\bP\d+\b"));
        Assert.That(printed, Does.Not.Contain("Added for `method-v0.3`"));
    }

    [Test]
    public void ThePublicPluginFiles_NameNoInternalHost()
    {
        IEnumerable<string> files = Directory.EnumerateFiles(Full("plugin"), "*", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Full(".claude-plugin")))
            .Append(Full("docs/getting-started.md"));
        Regex internalHost = new Regex(@"nurtur|briefyourmarket|atlassian\.net|tfs\.", RegexOptions.IgnoreCase);

        Assert.That(files.Where(file => internalHost.IsMatch(File.ReadAllText(file))).Select(Path.GetFileName), Is.Empty);
    }

    private static string Node(string script, string input, string argument = "")
    {
        string? node = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator)
            .Select(directory => Path.Combine(directory, "node.exe"))
            .FirstOrDefault(File.Exists);
        if (node is null)
        {
            Assert.Ignore("Node is not installed here.");
        }

        ProcessStartInfo start = new ProcessStartInfo(node!, $"\"{Full(script)}\" {argument}".TrimEnd())
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };

        using Process process = Process.Start(start)!;
        process.StandardInput.Write(input);
        process.StandardInput.Close();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit(30_000);
        return output;
    }

    private static JsonDocument Json(params string[] parts) => JsonDocument.Parse(File.ReadAllText(Full(Path.Combine(parts))));

    private static string Full(string relative) => Path.GetFullPath(Path.Combine(new SourceTree().Root, relative));
}
