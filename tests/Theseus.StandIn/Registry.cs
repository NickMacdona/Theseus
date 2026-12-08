using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Theseus.StandIn;

internal sealed class Registry
{
    private readonly string _path;
    private readonly int _pid;
    private readonly string _procStart;
    private readonly long _startedAt;
    private readonly string _sessionId;
    private readonly string _cwd;
    private readonly string? _name;
    private readonly bool _print;
    private string _status = "idle";
    private long _statusUpdatedAt;

    public Registry(StandInPaths paths, string sessionId, string? name, bool print)
    {
        using Process self = Process.GetCurrentProcess();
        _pid = self.Id;

        // The board's liveness probe compares this string with its own reading of the same value.
        _procStart = self.StartTime.ToFileTimeUtc().ToString();
        _path = paths.RegistryFile(_pid);
        _startedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _statusUpdatedAt = _startedAt;
        _sessionId = sessionId;
        _cwd = paths.WorkingDirectory;
        _name = name;
        _print = print;
    }

    public string Status => _status;

    public void Write() => Jsonl.WriteAtomically(_path, Entry().ToJsonString(Jsonl.Compact));

    public void SetStatus(string status)
    {
        if (status == _status)
        {
            return;
        }

        _status = status;
        _statusUpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Write();
    }

    public void Remove()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    private JsonObject Entry()
    {
        JsonObject entry = new()
        {
            ["pid"] = _pid,
            ["sessionId"] = _sessionId,
            ["cwd"] = _cwd,
            ["startedAt"] = _startedAt,
            ["procStart"] = _procStart,
            ["version"] = Program.Version,
            ["kind"] = _print ? "print" : "interactive",
            ["entrypoint"] = _print ? "sdk-cli" : "cli",
            ["status"] = _status,
            ["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            ["statusUpdatedAt"] = _statusUpdatedAt,
        };

        if (_name is not null)
        {
            entry["name"] = _name;
        }

        return entry;
    }
}
