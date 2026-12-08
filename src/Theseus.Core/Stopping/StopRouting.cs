using Theseus.Core.Domain;

namespace Theseus.Core.Stopping;

/// <summary>
/// Chooses how a stop request reaches a session, from what that session is doing.
///
/// The distinction that matters is between a session that will take another turn on its own and one
/// that will not. A working session ends its turn soon and the hook is waiting there; an idle one
/// will sit for ever unless something starts a turn. A session waiting on its user is neither: it
/// is at a prompt, and a keystroke there answers a question rather than writing a message.
/// </summary>
public static class StopRouting
{
    /// <summary>
    /// What is typed into an idle session to start its turn. A marker and nothing else: the hook
    /// carries the request, so a keystroke that lands somewhere unintended leaves one meaningless
    /// word rather than a paragraph of instructions. It reads as a missing command in a shell, and
    /// it says where it came from to anyone who finds it in a transcript.
    /// </summary>
    public const string NudgeMarker = "theseus-stop";

    /// <summary>What the user is told about sessions that were not asked again because they already have their stop.</summary>
    public static string DescribeUnderWay(int sessions) => sessions == 1
        ? "That session already has its stop and is finishing it; it closes once it has handed over and gone quiet."
        : $"{sessions} sessions already have their stops and are finishing them; each closes once it has handed over and gone quiet.";

    /// <summary>The route for one session, given what it reports and whether a hook is installed.</summary>
    /// <param name="alreadyAsked">
    /// Whether a request for this session is still waiting to be collected. Asking a second time
    /// while the first has not landed is how somebody says they would rather have the session back
    /// than have it finish, so the second ask cuts the turn short where the first waited for it.
    /// </param>
    /// <param name="alreadyDelivered">
    /// Whether this session has already been handed a stop it has not finished. It is then not asked again.
    /// </param>
    public static StopRoute For(SessionLifecycle lifecycle, bool hookInstalled, bool alreadyAsked = false,
        bool alreadyDelivered = false)
    {
        if (lifecycle is not (SessionLifecycle.Running or SessionLifecycle.Idle
            or SessionLifecycle.NeedsAttention or SessionLifecycle.Launching))
        {
            return StopRoute.None;
        }

        if (alreadyDelivered)
        {
            return StopRoute.AlreadyDelivered;
        }

        if (!hookInstalled)
        {
            return StopRoute.PasteYourself;
        }

        return lifecycle switch
        {
            SessionLifecycle.NeedsAttention => StopRoute.AnswerItFirst,
            SessionLifecycle.Idle => StopRoute.Nudge,
            _ when alreadyAsked => StopRoute.Interrupt,
            _ => StopRoute.WaitForTurnEnd,
        };
    }
}
