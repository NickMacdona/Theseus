using Theseus.Core.Launching;

namespace Theseus.Core.Lineage;

/// <summary>
/// Tells a fork who it is now. A fork starts with a conversation in which it was its parent, so every
/// launch of a forked card names its role in the environment, and the launch that makes the fork
/// opens with the card it has become.
/// </summary>
public sealed class LineageLaunchContributor(LineageBook book) : ILaunchContributor
{
    public void Contribute(LaunchDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (book.Lineage(draft.CardKey).Origin is { } origin)
        {
            draft.Environment[LineageText.RoleVariable] = origin.RoleName;
        }

        if (draft.ForkFromSessionId is not null && book.ExpectedOpening(draft.CardKey) is { } opening)
        {
            draft.OpeningFacts.Add(opening);
        }
    }
}
