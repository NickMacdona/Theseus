using System.Text.Json.Nodes;

namespace Theseus.Tests.StandIn;

/// <summary>
/// A hook script for Windows PowerShell 5.1, which every Windows runner has. It appends the marker
/// variable, a tab and its standard input to a log, and replies once per event with whatever the
/// test left in that event's reply file.
/// </summary>
internal sealed class TestHook
{
    public const string MarkerVariable = "THESEUS_TEST_MARK";

    private const string Script = """
        param([string]$Log, [string]$Replies)
        $reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), (New-Object System.Text.UTF8Encoding $false))
        $text = $reader.ReadToEnd().Trim()
        [System.IO.File]::AppendAllText($Log, $env:THESEUS_TEST_MARK + "`t" + $text + "`n")
        $hookEvent = ($text | ConvertFrom-Json).hook_event_name
        $reply = Join-Path $Replies ($hookEvent + '.json')
        if (Test-Path $reply) {
            $answer = Get-Content -Raw $reply | ConvertFrom-Json
            Remove-Item $reply
            if ($answer.stdout) { [Console]::Out.Write($answer.stdout) }
            if ($answer.stderr) { [Console]::Error.Write($answer.stderr) }
            exit ([int]$answer.exitCode)
        }
        exit 0
        """;

    public TestHook(string root)
    {
        string directory = Path.Combine(root, "hook");
        Directory.CreateDirectory(directory);
        ScriptPath = Path.Combine(directory, "hook.ps1");
        LogPath = Path.Combine(directory, "hook.log");
        RepliesDirectory = Path.Combine(directory, "replies");
        Directory.CreateDirectory(RepliesDirectory);
        File.WriteAllText(ScriptPath, Script);
    }

    public string ScriptPath { get; }

    public string LogPath { get; }

    public string RepliesDirectory { get; }

    public string Command =>
        $"powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{ScriptPath}\" -Log \"{LogPath}\" -Replies \"{RepliesDirectory}\"";

    /// <summary>A settings document registering this hook on each event, with an optional matcher.</summary>
    public string Settings(params string[] events)
    {
        JsonObject hooks = [];
        foreach (string hookEvent in events)
        {
            hooks[hookEvent] = new JsonArray(new JsonObject
            {
                ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = Command }),
            });
        }

        return new JsonObject { ["hooks"] = hooks }.ToJsonString();
    }

    /// <summary>The next run on this event prints these and exits with this code; later runs are silent.</summary>
    public void ReplyOnce(string hookEvent, string? stdout = null, string? stderr = null, int exitCode = 0) =>
        File.WriteAllText(Path.Combine(RepliesDirectory, hookEvent + ".json"), new JsonObject
        {
            ["stdout"] = stdout,
            ["stderr"] = stderr,
            ["exitCode"] = exitCode,
        }.ToJsonString());

    public IReadOnlyList<(string Marker, JsonObject Payload)> Runs()
    {
        if (!File.Exists(LogPath))
        {
            return [];
        }

        List<(string Marker, JsonObject Payload)> runs = [];
        foreach (string line in File.ReadAllLines(LogPath))
        {
            int tab = line.IndexOf('\t');
            if (tab >= 0 && JsonNode.Parse(line[(tab + 1)..]) is JsonObject payload)
            {
                runs.Add((line[..tab], payload));
            }
        }

        return runs;
    }
}
