namespace Theseus.Model.Waits;

/// <summary>What one answer to a wait does when pressed (1.6b): the view wires each to the action that settles it.</summary>
public enum WaitAnswerAction
{
    /// <summary>Answers with one of the options offered: given to the session, or recorded as the project's decision.</summary>
    Choose,

    /// <summary>Asks the owner for an answer in his own words, then gives or records it as <see cref="Choose"/> does.</summary>
    OwnWords,

    /// <summary>Holds a criterion's ask until the next phase starts, under Later.</summary>
    NotNow,

    /// <summary>Opens what the owner reads before deciding: a plan, a report or a proposal, with its own Accept and Reject.</summary>
    ReadAndDecide,

    /// <summary>Records an acceptance the owner gave in a session's terminal.</summary>
    RecordAcceptance,

    /// <summary>Brings the card's terminal forward, where it waits for him.</summary>
    GoToTerminal,

    /// <summary>Starts again an independent check whose start failed.</summary>
    StartCheckAgain,

    /// <summary>Lets a card paused for making no progress run again; it starts again too when Theseus made it.</summary>
    LetItRun,

    /// <summary>Leaves a card paused, and keeps the wait out of the list until it is paused again.</summary>
    LeavePaused,

    /// <summary>Lets a session start a card the owner paused.</summary>
    AllowStart,

    /// <summary>Keeps a card the owner paused from being started by a session.</summary>
    KeepPaused,

    /// <summary>Chooses the objective a linked card serves.</summary>
    ChooseObjective,

    /// <summary>Opens Options at the spending limits.</summary>
    ChangeLimit,

    /// <summary>Removes the cards Theseus made that are not needed, after showing them.</summary>
    ClearUp,

    /// <summary>The way on Theseus offers for an independent check that cannot run, such as choosing the folder.</summary>
    WayOn,

    /// <summary>Starts a stopped project, so its checks can run.</summary>
    StartProject,

    /// <summary>Gives the ask to the project's lead to chase.</summary>
    AskLead,

    /// <summary>Starts the session that writes the independent test cases again, in a fresh session.</summary>
    RunAgain,

    /// <summary>Shows a card's runs, cost and how each ended, so it can be looked at before it is run again.</summary>
    OpenCard,

    /// <summary>Keep a card in the project the answer names, removing it from the others that name it.</summary>
    KeepInProject,
}
