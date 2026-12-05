using Theseus.Model.Proposals;

namespace Theseus.Model.Projects;

/// <summary>What a project's overview needs that neither its file nor its pieces hold.</summary>
/// <param name="Proposals">Every proposal; the pending ones raised by the project's cards wait for the owner.</param>
/// <param name="StartRequests">Sessions' requests to start cards the owner paused.</param>
/// <param name="TitleOf">A card's title from its key.</param>
public sealed record ProjectOverviewFacts(
    IEnumerable<WorkstreamProposal> Proposals,
    IEnumerable<StartRequest> StartRequests,
    Func<string, string> TitleOf)
{
    /// <summary>The project's verifier cards that should not be kept.</summary>
    public IReadOnlyList<WrongVerifier> WrongVerifiers { get; init; } = [];

    /// <summary>The line its last clear-up leaves while it can be undone, or null.</summary>
    public string? ClearUpNotice { get; init; }

    /// <summary>What Theseus is doing itself for its checks.</summary>
    public IReadOnlyList<string> Underway { get; init; } = [];

    /// <summary>Waits the shell works out that the file and pieces cannot say.</summary>
    public IReadOnlyList<WaitItem> OtherWaits { get; init; } = [];

    /// <summary>The owner's names, for criteria lines written before the <c>on &lt;who&gt;:</c> form.</summary>
    public IReadOnlyCollection<string> OwnerNames { get; init; } = [];
}
