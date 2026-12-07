using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Model.Questions;
using Theseus.Model.Settings;
using Theseus.Model.Stopping;
using Theseus.Model.Terminal;

namespace Theseus.App.ViewModels;

/// <summary>
/// A question a session asked with ask_owner is answered in Theseus (2.4e, Nigel 2026-11-26: "The board is showing two
/// things waiting for me, to answer it buttons, but there is nothing to answer in those sessions"). Answer it opens the
/// question here; the answer goes as tells and duties go, and Go to its tab stays for a session that has one.
/// </summary>
public sealed partial class ShellViewModel
{
    private OwnerAnswering? _answering;

    /// <summary>Shows a question to answer, and gives back the model once it closes; set by the app.</summary>
    public Func<AnswerQuestionViewModel, AnswerQuestionViewModel?>? AskAnswer { get; set; }

    private OwnerAnswering Answering => _answering ??= new OwnerAnswering(Questions, Tells);

    /// <summary>
    /// Answer it on a card's wait: its open question opens here; a card stopped at a prompt, at the question tool in its
    /// tab, or with nothing recorded, is brought forward as before, since only its tab can answer that, and a marker typed
    /// into an open dialog would answer it.
    /// </summary>
    /// <param name="cardKey">The card asking.</param>
    /// <param name="given">The option pressed on its row (1.6b); null asks for the answer in its window.</param>
    public void AnswerQuestion(string cardKey, string? given = null)
    {
        if (Board.Card(cardKey) is not { } card)
        {
            return;
        }

        if (card.Prompt is not null || card.Question is not { IsOpen: true } question || card.Workstream.LastSessionId is not { } sessionId
            || (given is null && AskAnswer is null)
            || string.Equals(Sessions.Find(sessionId)?.Status, "waiting", StringComparison.OrdinalIgnoreCase))
        {
            FocusCardCommand.Execute(card);

            // An option pressed on its row was not given, so it is said rather than lost (review of 1.6b, nit 7).
            if (given is not null)
            {
                Notice = $"\"{given}\" was not given: {card.Title} waits in its terminal, which is brought forward to answer there.";
            }

            return;
        }

        AnswerReach reach = ReachOf(card);
        string answer;

        if (given is not null)
        {
            answer = given;
        }
        else
        {
            AnswerQuestionViewModel? model = AskAnswer!(new AnswerQuestionViewModel(card.Title, question, reach == AnswerReach.Tab, ReachesWhen(reach)));

            if (model is null)
            {
                return;
            }

            if (model.GoToTab)
            {
                FocusCardCommand.Execute(card);

                return;
            }

            if (model.Answer is not { } typed)
            {
                return;
            }

            answer = typed;
        }

        if (reach is AnswerReach.Tab or AnswerReach.Headless && !HookInstallation.IsInstalled(SettingsFile()))
        {
            Notice = $"Theseus's stop hook is not installed, so the answer cannot reach {card.Title}; answer it in its tab.";

            return;
        }

        OwnerAnswerOutcome outcome = Answering.Answer(new OwnerAnswerTarget(card.Key, card.Title, sessionId, reach), answer, _clock.UtcNow,
            wake: () => StepsFor([card]).FirstOrDefault() is { } step && Wake(step, HandInMarker) == ConsoleTypingOutcome.Sent,
            resume: () =>
            {
                StartMany([card.Workstream], trigger: "AnswerOnTheBoard");

                return Tells.Waiting.Waiting(sessionId) is null ? null : _launcher.LastRefusal ?? "it did not start";
            });

        TheseusLog.Information("Answered {Workstream}'s question on the board: {Route}", card.Key, outcome.Route);
        _stores.CardEvents.Append(new CardEvent(_clock.UtcNow, card.Key, outcome.Said) { Kind = CardEventKind.Answered });
        Notice = outcome.Said;
        SyncLifecycles();
    }

    // A headless run going or queued first: it has no tab, though the registry may list its session.
    private AnswerReach ReachOf(WorkstreamCardViewModel card)
    {
        if (Headless?.Holds(card.Key) == true)
        {
            return AnswerReach.Headless;
        }

        if (card.IsLive)
        {
            return AnswerReach.Tab;
        }

        TheseusSettings settings = _settings.Read();
        Workstream workstream = card.Workstream;
        bool heldBack = workstream.IsPaused || workstream.IsBlocked || workstream.IsArchived
                       || settings.CardsStoppedByOwner.Contains(card.Key, StringComparer.OrdinalIgnoreCase)
                       || (workstream.Project is { } project && settings.ProjectRunStates.ContainsKey(project));

        return heldBack ? AnswerReach.HeldBack : AnswerReach.Ended;
    }

    private static string ReachesWhen(AnswerReach reach) => reach switch
    {
        AnswerReach.Tab => "Your answer is typed into its tab as its next turn.",
        AnswerReach.Headless => "It runs headless: your answer is given to it when its turn ends.",
        AnswerReach.Ended => "Its session has ended: it is resumed with your answer.",
        _ => "It is stopped: your answer is kept and given to it when it next runs.",
    };
}
