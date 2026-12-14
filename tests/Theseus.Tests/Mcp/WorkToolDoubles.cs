using Theseus.Core.Mcp;
using Theseus.Core.Refresh;

namespace Theseus.Tests.Mcp;

/// <summary>A card that gains every key it is given once, and keeps the calls.</summary>
internal sealed class RecordingCardIssues : ICardIssues
{
    public List<(string Card, string Issue)> Added { get; } = [];

    public Task<bool> AddAsync(string cardKey, string issue, CancellationToken cancellationToken)
    {
        if (Added.Contains((cardKey, issue)))
        {
            return Task.FromResult(false);
        }

        Added.Add((cardKey, issue));

        return Task.FromResult(true);
    }
}

internal sealed class CountingRefreshRequests : IRefreshRequests
{
    public List<string> Reasons { get; } = [];

    public void Request(string reason)
    {
        lock (Reasons)
        {
            Reasons.Add(reason);
        }
    }
}
