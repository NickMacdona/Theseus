using Theseus.Core.Domain;
using Theseus.Core.Sessions;

namespace Theseus.Core.Refresh;

/// <summary>The board as it stood when a refresh began: safe to read from any thread.</summary>
public sealed record BoardSnapshot(
    IReadOnlyList<Workstream> Cards,
    IReadOnlyList<LiveSession> Sessions,
    DateTimeOffset NowUtc);
