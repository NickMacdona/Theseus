using Theseus.Core.Pack;

namespace Theseus.Core.Launching;

/// <summary>Tells a session that opens on a card in a pack stage which stage that is, with the stage's facts.</summary>
/// <param name="laneOf">The lane a card is in now, or null when the board does not know the card.</param>
public sealed class StageOpeningContributor(IPackStages stages, Func<string, string?> laneOf) : ILaunchContributor
{
    public void Contribute(LaunchDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (stages.StageFor(laneOf(draft.CardKey)) is { } stage)
        {
            draft.OpeningFacts.Add(stage.Line);
        }
    }
}
