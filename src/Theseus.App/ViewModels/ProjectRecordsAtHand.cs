using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>What a project view shows from a project's records: the specs at their gates and each piece's evidence.</summary>
public sealed class ProjectRecordsAtHand
{
    private readonly ProjectFileReading _reading;

    /// <summary>Reads what one project's records hold.</summary>
    public ProjectRecordsAtHand(ProjectFileReading reading)
    {
        _reading = reading;
    }

    /// <summary>The spec of each piece that has one to accept or confirm, by piece name.</summary>
    public Dictionary<string, SpecAtGate> Specs(string project, IReadOnlyList<PieceOfWork> pieces)
    {
        Dictionary<string, SpecAtGate> specs = new Dictionary<string, SpecAtGate>(StringComparer.Ordinal);

        // A session can report an acceptance for any piece with a spec, freeform included, and its Confirm… needs the spec.
        foreach (PieceOfWork piece in pieces.Where(piece => piece.Reported is not null
                     || piece.Stages.OfType<SpecStageNode>().Any(stage => stage.AwaitsAcceptance)))
        {
            if (_reading.Artefacts.GetValueOrDefault(piece.Name) is { } artefacts
                && SpecAtGate.For(project, piece.Name, piece.Pipeline, artefacts) is { } spec)
            {
                specs[piece.Name] = spec;
            }
        }

        return specs;
    }

    /// <summary>A piece's last evidence result, or why there is none.</summary>
    public string EvidenceOf(string piece)
    {
        if (_reading.Artefacts.GetValueOrDefault(piece)?.EvidenceText is not { } text)
        {
            return "none written";
        }

        return EvidenceBlockReader.Last(text) switch
        {
            null => "no block",
            { Result: { } result } => result,
            { Problem: var problem } => problem ?? "no result",
        };
    }
}
