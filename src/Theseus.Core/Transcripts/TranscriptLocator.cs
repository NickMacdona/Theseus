namespace Theseus.Core.Transcripts;

internal sealed record TranscriptFile(TranscriptSource Source, string? MetaPath);

/// <summary>
/// Finds a session's files under the projects directory: its transcript at
/// &lt;project&gt;/&lt;session&gt;.jsonl and its sub-agents at any depth under
/// &lt;project&gt;/&lt;session&gt;/subagents, which is where workflow agents are written too. The
/// project folder is searched for once per session and remembered.
/// </summary>
internal sealed class TranscriptLocator(string projectsDirectory)
{
    private const string AgentPrefix = "agent-";
    private const string TranscriptExtension = ".jsonl";
    private const string MetaExtension = ".meta.json";

    private readonly Dictionary<string, string> _projects = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    public IReadOnlyList<TranscriptFile> Enumerate(string sessionId)
    {
        if (ProjectOf(sessionId) is not { } project)
        {
            return [];
        }

        List<TranscriptFile> files = [];
        string main = Path.Combine(project, sessionId + TranscriptExtension);
        if (File.Exists(main))
        {
            files.Add(new TranscriptFile(new TranscriptSource(sessionId, null, main), null));
        }

        string subagents = Path.Combine(project, sessionId, "subagents");
        if (!Directory.Exists(subagents))
        {
            return files;
        }

        List<string> agents;
        try
        {
            agents = Directory.EnumerateFiles(subagents, AgentPrefix + "*" + TranscriptExtension, SearchOption.AllDirectories).ToList();
        }
        catch (DirectoryNotFoundException)
        {
            return files;
        }

        agents.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (string agent in agents)
        {
            string name = Path.GetFileName(agent);
            string agentId = name[AgentPrefix.Length..^TranscriptExtension.Length];
            string meta = Path.Combine(Path.GetDirectoryName(agent)!, AgentPrefix + agentId + MetaExtension);
            files.Add(new TranscriptFile(new TranscriptSource(sessionId, agentId, agent), meta));
        }

        return files;
    }

    public void Forget(string sessionId)
    {
        lock (_gate)
        {
            _projects.Remove(sessionId);
        }
    }

    private string? ProjectOf(string sessionId)
    {
        lock (_gate)
        {
            if (_projects.TryGetValue(sessionId, out string? known) && Holds(known, sessionId))
            {
                return known;
            }

            _projects.Remove(sessionId);
        }

        if (!Directory.Exists(projectsDirectory))
        {
            return null;
        }

        string? found = Directory.EnumerateDirectories(projectsDirectory).FirstOrDefault(project => Holds(project, sessionId));
        if (found is not null)
        {
            lock (_gate)
            {
                _projects[sessionId] = found;
            }
        }

        return found;
    }

    private static bool Holds(string project, string sessionId) =>
        File.Exists(Path.Combine(project, sessionId + TranscriptExtension))
        || Directory.Exists(Path.Combine(project, sessionId));
}
