namespace Theseus.Model.Projects;

/// <summary>What review and tests ask of the board: the step's Review and Tests cards, and its building card.</summary>
public interface ICheckCards
{
    /// <summary>
    /// The step's card of this role, made beneath it if it has none, planned whole with its brief and the step's worktree as
    /// its folder; its key. Throws <see cref="InvalidOperationException"/>, saying why, when it cannot be made.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="role">Reviewer or Tester.</param>
    /// <param name="reach">The folders the card's sessions reach besides the step's own.</param>
    /// <param name="brief">The brief of this pass, the card's prompt.</param>
    string CardFor(CheckStepFacts step, Domain.WorkstreamRole role, IReadOnlyList<string> reach, string brief);

    /// <summary>Whether a card's session is running or starting.</summary>
    bool IsRunning(string key);

    /// <summary>Starts a card afresh with this brief; null once it is starting, else why it could not be started.</summary>
    string? Start(string key, string brief);

    /// <summary>Tells the building card something: queued for its next turn when it runs, else given when it next starts.</summary>
    /// <param name="builder">The building card.</param>
    /// <param name="text">What it is told.</param>
    /// <param name="start">Whether to start it, if it is stopped, so it acts on what it is told.</param>
    void Tell(string builder, string text, bool start);

    /// <summary>Pauses the building card, saying why.</summary>
    void Pause(string builder, string reason);
}
