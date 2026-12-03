namespace Theseus.App.ViewModels;

/// <summary>The project view's commands that a host may not be able to run, each answered by <see cref="IProjectCommands.WhyNot"/>.</summary>
public enum ProjectCommand
{
    AddToProject,
    OpenReport,
    ShowRecords,
    OpenLinks,
    TellCard,
    ReviewProposal,
    AnswerStartRequest,
    AnswerQuestion,
    LeavePaused,
    UnpauseAndStart,
    StartProject,
    StartVerifier,
    ClearVerifiers,
    ResetBreaker,
    ResetBreakerAndStart,
    CheckNow,
    RunWriterAgain,
    GoToPlace,
    OpenCard,
    OpenOptions,
    UndoClearVerifiers,
    DismissClearUp,
    CloseProject,
    ArchiveProject,
    KeepInProject,
}
