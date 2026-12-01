using System.Text.Json;
using Theseus.Core.Persistence;

namespace Theseus.Core.Proposals;

/// <summary>
/// <c>proposals.json</c>: every proposal, decided ones included, rewritten whole on each change. A file that is there but
/// cannot be read opens with no proposals and is never saved over until the owner chooses what to do (Nigel, 2026-12-01).
/// </summary>
public sealed class ProposalStateStore
{
    private readonly GuardedFile _file;

    /// <summary>Creates a store over a file.</summary>
    public ProposalStateStore(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _file = new GuardedFile(filePath, "the proposals for new workstreams", StoreFailureMode.ReadOnly, health);
    }

    /// <summary>Where it is kept.</summary>
    public string FilePath { get; }

    /// <summary>The store's file, with the owner's ways out when it cannot be read.</summary>
    public GuardedFile File => _file;

    /// <summary>Every proposal in the file.</summary>
    public IReadOnlyList<WorkstreamProposal> Load() =>
        _file.Open(text => JsonSerializer.Deserialize<List<WorkstreamProposal>>(text, TheseusJson.Readable)) ?? [];

    /// <summary>Replaces the file with these proposals; whether it was saved.</summary>
    public bool Save(IReadOnlyList<WorkstreamProposal> proposals) =>
        _file.Write(JsonSerializer.Serialize(proposals, TheseusJson.Readable));
}
