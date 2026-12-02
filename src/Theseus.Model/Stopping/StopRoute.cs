namespace Theseus.Model.Stopping;

/// <summary>How a stop request will actually reach one session.</summary>
public enum StopRoute
{
    /// <summary>Nothing to do: no session, or one the board does not follow.</summary>
    None,

    /// <summary>
    /// The session is working. The request is left for the hook, which delivers it when the turn
    /// ends - so the handoff is written from a settled state rather than mid-edit.
    /// </summary>
    WaitForTurnEnd,

    /// <summary>
    /// The session is idle and will take no turn on its own, so nothing will fire the hook. One
    /// keystroke starts a turn; the hook supplies the request.
    /// </summary>
    Nudge,

    /// <summary>
    /// The session is waiting on the user. It is at a prompt, where a keystroke is an answer to a
    /// question rather than a message, so it is brought to the front and left alone. The request
    /// keeps: answering resumes the turn, and the hook delivers it at the end of that turn.
    /// </summary>
    AnswerItFirst,

    /// <summary>
    /// The session was already asked and is still working, and whoever asked has asked again. The
    /// turn is cut short the way a person cuts one short - Escape - and a keystroke then starts the
    /// turn that carries the request.
    /// <para>
    /// This is not the first thing tried, because a turn ended on purpose leaves the work in a state
    /// its handoff can describe, and a turn cut in half may not. Asking twice is how somebody says
    /// they would rather have the session back than have it finish.
    /// </para>
    /// </summary>
    Interrupt,

    /// <summary>
    /// No hook is installed, so nothing will deliver the request whatever the session is doing. The
    /// request goes on the clipboard and the tab comes forward.
    /// </summary>
    PasteYourself,

    /// <summary>
    /// The session has already been handed its stop and is finishing it. It is not asked again: telling it twice
    /// can interrupt it while it writes the handoff (resumed-stop rule 3, Nigel 2026-11-18). The board checks at
    /// once whether it can now be closed.
    /// </summary>
    AlreadyDelivered,
}
