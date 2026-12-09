using System.Text.Json;
using Theseus.Core.Attention;
using Theseus.Core.Persistence;

namespace Theseus.Core.AgentTime;

/// <summary>
/// The attended intervals the board has sampled, by workstream key. The attention file is only
/// appended to, so each refresh parses what was added since the last one.
/// </summary>
public sealed class AttendedTimeReader
{
    private readonly TailedFile _file;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, List<UtcSpan>> _byWorkstream = new(StringComparer.OrdinalIgnoreCase);

    public AttendedTimeReader(string attentionFile) => _file = new TailedFile(attentionFile);

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            (IReadOnlyList<string> lines, bool restarted) = await _file.ReadNewAsync(cancellationToken).ConfigureAwait(false);

            if (lines.Count == 0 && !restarted)
            {
                return;
            }

            Dictionary<string, List<UtcSpan>> next = new(StringComparer.OrdinalIgnoreCase);

            if (!restarted)
            {
                foreach ((string key, List<UtcSpan> spans) in _byWorkstream)
                {
                    next[key] = [.. spans];
                }
            }

            foreach (string line in lines)
            {
                if (Read(line) is not { Kind: AttentionKind.Attended } interval || interval.End <= interval.Start)
                {
                    continue;
                }

                if (!next.TryGetValue(interval.Workstream, out List<UtcSpan>? spans))
                {
                    spans = [];
                    next[interval.Workstream] = spans;
                }

                spans.Add(new UtcSpan(interval.Start.ToUniversalTime(), interval.End.ToUniversalTime()));
            }

            _byWorkstream = next;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The attended intervals read so far for one workstream.</summary>
    public IReadOnlyList<UtcSpan> For(string workstreamKey) =>
        _byWorkstream.TryGetValue(workstreamKey, out List<UtcSpan>? spans) ? spans : [];

    // The attention log itself skips a line it cannot read, so a newer or older line shape costs that line only.
    private static AttentionInterval? Read(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<AttentionInterval>(line, TheseusJson.Compact);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
