using System.Text;
using System.Text.Json;
using Theseus.Core.Domain;
using Theseus.Core.Persistence;
using Theseus.Core.Running;
using Theseus.Core.Settings;
using Theseus.Tests.Projects;

namespace Theseus.Tests.Performance;

/// <summary>
/// The performance fixture (architecture remediation R0.4, 2026-12-01): 50 live cards, 200 archived, 10 projects and a
/// 100,000-line runs.jsonl, written once to a temporary folder through the stores' own formats. Every card has a working
/// folder with a few subfolders, so the handover search has something to scan, as it has on a real machine.
/// </summary>
internal sealed class SyntheticDataFolder : IDisposable
{
    public const int LiveCards = 50;
    public const int ArchivedCards = 200;
    public const int ProjectCount = 10;
    public const int RunLines = 100_000;
    public const int LedgerLines = 10_000;

    private static readonly DateTimeOffset Start = new(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private SyntheticDataFolder(DataFolderPaths paths, IReadOnlyList<string> keys)
    {
        Paths = paths;
        Keys = keys;
    }

    /// <summary>Where everything is.</summary>
    public DataFolderPaths Paths { get; }

    /// <summary>Every card's key, the live ones first.</summary>
    public IReadOnlyList<string> Keys { get; }

    /// <summary>The live cards' keys.</summary>
    public IEnumerable<string> LiveKeys => Keys.Take(LiveCards);

    /// <summary>Writes the fixture to a new temporary folder.</summary>
    public static SyntheticDataFolder Create()
    {
        string root = Path.Combine(Path.GetTempPath(), $"theseus-perf-{Guid.NewGuid():N}");
        DataFolderPaths paths = DataFolderPaths.In(root, Path.Combine(root, "plans"), Path.Combine(root, "projects"));
        List<string> keys = [.. Enumerable.Range(0, LiveCards + ArchivedCards).Select(index => $"card-{index:000}")];

        Directory.CreateDirectory(root);
        WriteCards(paths, root, keys);
        WriteProjects(paths.Projects, keys);
        WriteRuns(paths.Runs, root, keys);
        WriteLedger(paths.Ledger, keys);
        new SettingsStore(paths.Settings).Write(TheseusSettings.Default with
        {
            PlanDirectory = paths.Plans,
            ProjectsFolder = paths.Projects,
        });

        return new SyntheticDataFolder(paths, keys);
    }

    /// <summary>The working folder of a card.</summary>
    public static string WorkingFolder(string root, string key) => Path.Combine(root, "work", key);

    public void Dispose()
    {
        if (Directory.Exists(Paths.Root))
        {
            Directory.Delete(Paths.Root, recursive: true);
        }
    }

    private static void WriteCards(DataFolderPaths paths, string root, List<string> keys)
    {
        PlanStore plans = new(paths.Plans);
        List<WorkstreamSidecar> sidecars = [];

        for (int index = 0; index < keys.Count; index++)
        {
            string key = keys[index];
            string folder = WorkingFolder(root, key);

            foreach (string child in new[] { "src", "tests", "docs" })
            {
                Directory.CreateDirectory(Path.Combine(folder, child));
                File.WriteAllText(Path.Combine(folder, child, "README.md"), $"# {key} {child}\n");
            }

            plans.Write(key, new SessionPlan(index, $"Workstream {index}", "#208DD7", folder, [], null,
                Start.AddHours(index).ToString("O"), "Carry on."));
            sidecars.Add(new WorkstreamSidecar(key, index % 3 == 0 ? "In progress" : "New", IsBlocked: false,
                IsArchived: index >= LiveCards, ColorIsManual: false, ReopenTomorrow: index < LiveCards, [], null,
                $"session-{index:000}", Start, Start.AddHours(index)));
        }

        new BoardStore(paths.Board).Write(sidecars);
    }

    private static void WriteProjects(string projects, List<string> keys)
    {
        for (int project = 0; project < ProjectCount; project++)
        {
            string home = Path.Combine(projects, $"project-{project}");
            StringBuilder body = new();

            for (int objective = 0; objective < 5; objective++)
            {
                string[] slugs = [.. keys.Skip(project * 25 + objective * 5).Take(5)];

                body.Append($"## Phase {objective}: Phase\n\n### Objective {objective}.1: Something\n- [ ] A criterion.\n- [x] Another.\n\n")
                    .Append("**Pipeline:** feature\n")
                    .Append("| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n")
                    .Append(string.Concat(slugs.Select(slug => $"| A workstream | {slug} | owner/{slug} | a-repo |\n")))
                    .Append('\n');

                foreach (string slug in slugs)
                {
                    Directory.CreateDirectory(Path.Combine(home, "work", slug));
                    File.WriteAllText(Path.Combine(home, "work", slug, "BRIEF.md"), $"# Brief: {slug}\n\nWhat to do.\n");
                }
            }

            Directory.CreateDirectory(home);
            File.WriteAllText(Path.Combine(home, "project.md"),
                TestProjectsFolder.ProjectText($"Project {project}", body: body.ToString()));
        }
    }

    private static void WriteRuns(string path, string root, List<string> keys)
    {
        using StreamWriter writer = new(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        Random random = new(4242);
        List<Guid> open = [];

        for (int line = 0; line < RunLines; line++)
        {
            if (open.Count > 0 && random.Next(3) == 0)
            {
                Guid ended = open[^1];
                open.RemoveAt(open.Count - 1);
                writer.Write(JsonSerializer.Serialize(new RunEnd(ended, Start.AddMinutes(line), 0, SessionExitReason.ClosedCleanly),
                    TheseusJson.Compact));
            }
            else
            {
                string key = keys[random.Next(keys.Count)];
                Guid id = new(random.Next(), (short)line, (short)(line >> 16), [1, 2, 3, 4, 5, 6, 7, 8]);
                open.Add(id);
                writer.Write(JsonSerializer.Serialize(new SessionRun(id, $"session-{line}", key, WorkingFolder(root, key), null,
                    SessionLaunchMode.Resume, "Carry on.", key, "#208DD7", Start.AddMinutes(line), null, 1000 + line, 2000 + line,
                    null, SessionExitReason.Unknown), TheseusJson.Compact));
            }

            writer.Write('\n');
        }
    }

    private static void WriteLedger(string path, List<string> keys)
    {
        StringBuilder lines = new();

        for (int line = 0; line < LedgerLines; line++)
        {
            lines.Append(JsonSerializer.Serialize(new RunRecord(Guid.NewGuid(), keys[line % keys.Count], "project-0", $"session-{line}",
                RunReason.Owner, Start.AddMinutes(line), Start.AddMinutes(line + 20), RunOutcome.Completed, 0.42m,
                new RunTokens(1000, 2000, 300, 40000)), TheseusJson.Compact)).Append('\n');
        }

        File.WriteAllText(path, lines.ToString());
    }
}
