using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Model.Stopping;

namespace Theseus.App.ViewModels;

public sealed partial class ShellViewModel
{
    private SessionTells? _sessionTells;

    private SessionTells Tells => _sessionTells ??= new SessionTells(new StopRequestStore(StopRequestRoot.Tells), _ownerEvents);

    /// <summary>The prompts sessions are stopped at, as the hook recorded them (1.6).</summary>
    public Theseus.Model.Questions.PermissionPromptStore Prompts { get; } = new(Theseus.Model.Questions.PermissionPromptStore.DefaultRoot);

    /// <summary>Opens the New dialog for a follow-on spawned from a card.</summary>
    public RelayCommand SpawnFollowOnCommand { get; }

    /// <summary>
    /// Tells a card's session of something the owner did on the board (1.1e AC 27a): logged for events(), and given to a
    /// running session with its next turn, joined to anything else still waiting for it. Whether a session was running.
    /// It never starts a card.
    /// </summary>
    private bool Tell(WorkstreamCardViewModel? card, string text) =>
        card is not null && Tells.Tell(card.Key, card.Title, card.IsLive, card.Workstream.LastSessionId, text, DateTimeOffset.UtcNow);

    /// <summary>events() (1.1e AC 27a): what the owner did on the board that concerns the calling card, since it last asked.</summary>
    public string EventsFor(string callerKey) =>
        OwnerEvents.Describe(_ownerEvents.TakeNew(callerKey, DateTimeOffset.UtcNow), TimeZoneInfo.Local);

    /// <summary>
    /// A report was confirmed on the board. A verifier's job ends there, so its card is stopped as a Stop press would
    /// stop it; any other finished card is ended by <see cref="EndFinishedCards"/> once it is idle.
    /// </summary>
    public void ReportConfirmed(Link link)
    {
        PieceEvents?.ReportConfirmed(link, Board.Cards.FirstOrDefault(card => string.Equals(card.Workstream.Key, link.From, StringComparison.OrdinalIgnoreCase))?.Workstream);

        ArgumentNullException.ThrowIfNull(link);

        // Its recipient is told (1.1e AC 27a); in a project a stopped one is started with it (sessions-run-the-project 16a).
        var confirmed = OwnerEvents.Confirmed(link.Kind, Board.Card(link.From)?.Title ?? link.From, link.Output);

        // Only a report back starts its parent: accepting a hand-over tells the card it was for (review of PR 2, finding 3).
        if (!Tell(Board.Card(link.To), confirmed) && link.Kind == LinkKind.ReportsBack && Board.Card(link.To) is { } parent
            && ReportConfirmStart.StartsParent(parent.Workstream, parent.IsLive))
        {
            var before = parent.Workstream;

            if (before.IsPaused)
            {
                parent.Workstream = before with { IsPaused = false, PausedBy = null, PauseReason = null };
                Board.Persist(parent);
            }

            if (StartForSession([parent.Workstream with { StartInstruction = confirmed }], "ReportConfirmed") is { } notStarted)
            {
                parent.Workstream = parent.Workstream with { IsPaused = before.IsPaused, PausedBy = before.PausedBy, PauseReason = before.PauseReason };
                Board.Persist(parent);
                Warn(notStarted);
            }
            else
            {
                _cardEvents.Append(new CardEvent(DateTimeOffset.UtcNow, parent.Key,
                    $"Started by your confirming {Board.Card(link.From)?.Title ?? link.From}'s report"));
            }
        }

        if (Board.Card(link.From) is not { IsLive: true } card
            || !VerifierEnding.StopsOnConfirm(link.Kind, card.Workstream.Role))
        {
            return;
        }

        TheseusLog.Information("Stopping {Verifier}: its report was confirmed, so its job is done", card.Key);
        BeginStop(CardSteps(card));
    }

    /// <summary>Tells a card's session by its key, logged for events() even when the card is not on the board just now.</summary>
    private void TellKey(string key, string text)
    {
        if (Board.Card(key) is { } card)
        {
            Tell(card, text);
        }
        else
        {
            Tells.Tell(key, key, false, null, text, DateTimeOffset.UtcNow);
        }
    }
}
