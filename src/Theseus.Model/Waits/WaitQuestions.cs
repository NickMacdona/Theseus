using System.Globalization;
using Theseus.Model.Projects;

namespace Theseus.Model.Waits;

/// <summary>
/// Every kind of wait as a question with its answers: what is asked, why it matters,
/// and buttons labelled with their outcome. The one place a wait's words are chosen, so every kind has an answer and no
/// internal word stands alone.
/// </summary>
public static class WaitQuestions
{
    /// <summary>The label of the answer that asks for the owner's own words.</summary>
    public const string OwnWordsLabel = "Answer in my own words…";

    /// <summary>The wait as a question, or null for what is not a wait, such as an answer on its way.</summary>
    public static WaitQuestion? For(WaitItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        string work = item.Subject ?? "This work";
        string why = Why(item);

        return item.Kind switch
        {
            WaitKind.Delivering => null,
            WaitKind.AcceptSpec => new WaitQuestion($"Is the plan for {work} what you want built?", why,
            [
                new("Read the plan and decide…", "Accepting it lets the work go on to be built; sending it back returns it with your changes.",
                    WaitAnswerAction.ReadAndDecide),
            ]),
            WaitKind.ConfirmAcceptance => new WaitQuestion($"You accepted the plan for {work} in its terminal. Record that?", why,
            [
                new("Record my acceptance", "It is recorded and the work goes on to be built.", WaitAnswerAction.RecordAcceptance),
                new("Read the plan first…", "The plan opens, with Accept and Send back.", WaitAnswerAction.ReadAndDecide),
            ]),
            WaitKind.Answer when item.InTerminal || item.Question is null => new WaitQuestion(
                $"{work} is waiting for you in its terminal. Go there?", why,
                [new("Go to its terminal", "Its terminal comes to the front, where it is waiting for you.", WaitAnswerAction.GoToTerminal)]),
            WaitKind.Answer => new WaitQuestion(item.Question!, why,
            [
                .. item.Options.Select(option => new WaitAnswer($"Answer: {option}", $"\"{option}\" is given to {work} as your answer.",
                    WaitAnswerAction.Choose, option)),
                new(OwnWordsLabel, $"Your words are given to {work} as your answer.", WaitAnswerAction.OwnWords),
            ]),
            WaitKind.Unblock => new WaitQuestion($"{work} says it cannot go on. Look at why?", why,
                [new("See why it is stuck", "Its terminal comes to the front, where it says what it needs.", WaitAnswerAction.GoToTerminal)]),
            WaitKind.AddToObjective => new WaitQuestion($"{work} belongs to this project but serves no objective yet. Which one should it serve?", why,
                [new("Choose its objective…", "It is listed under that objective in the project file.", WaitAnswerAction.ChooseObjective)]),
            WaitKind.ConfirmReport => new WaitQuestion($"{work} says it is finished. Accept its report?", why,
                [new("Read the report and decide…", "Accepting it lets its objective's criteria be ticked.", WaitAnswerAction.ReadAndDecide)]),
            WaitKind.Proposal => new WaitQuestion($"Start new work, {work}?", why,
                [new("Read the proposal and decide…", "Approving it adds the work to the board; rejecting it tells whoever proposed it.", WaitAnswerAction.ReadAndDecide)]),
            WaitKind.StartVerifier => new WaitQuestion($"The independent check of {work} did not start. Try again?", why,
                [new("Start the check again", "A fresh session starts and checks the work.", WaitAnswerAction.StartCheckAgain)]),
            WaitKind.StartRequest => new WaitQuestion($"{work} is paused by you, and a session asks to start it. Let it start?", why,
            [
                new("Let it start", "Your pause is lifted and it starts with the session's instruction.", WaitAnswerAction.AllowStart),
                new("Keep it paused", "It stays paused and the session is told.", WaitAnswerAction.KeepPaused),
            ]),
            WaitKind.ClearVerifiers => new WaitQuestion("Remove the cards Theseus made that are not needed?", why,
                [new("Review and remove…", "The cards are listed; those you remove go, and you can undo it.", WaitAnswerAction.ClearUp)]),
            WaitKind.CheckCannotRun when item.CheckBlock == CheckBlock.ProjectStopped => new WaitQuestion(
                $"The independent check of {work} cannot run while the project is stopped. Start the project?", why,
                [new("Start the project", "The project's cards may run again, and the check starts.", WaitAnswerAction.StartProject)]),
            WaitKind.CheckCannotRun when item.CheckBlock == CheckBlock.WriterPaused => new WaitQuestion(
                $"You paused the session that writes the independent test cases, so {work} cannot be checked. Let it run again?", why,
            [
                new("Let it run again", "Your pause is lifted and it starts, so it writes test cases for this work.", WaitAnswerAction.LetItRun),
                .. item.Since is null ? Array.Empty<WaitAnswer>() :
                [
                    new WaitAnswer("Leave it paused", $"{work} stays unchecked, and this question is not asked again unless you pause it again.",
                        WaitAnswerAction.LeavePaused),
                ],
            ]),
            WaitKind.CheckCannotRun => new WaitQuestion($"The independent check of {work} cannot run. Set it going?", why,
                [new("Set the check going…", "Theseus shows what is missing and puts it right with you.", WaitAnswerAction.WayOn)]),
            WaitKind.Decide => Decide(item, why),
            WaitKind.Outside => new WaitQuestion($"Waiting on {item.Who}: {Sentence(item.Question ?? item.Ask)}", why,
                [new("Ask the lead to chase it", $"The project's lead is asked to get the answer from {item.Who}.", WaitAnswerAction.AskLead)]),
            WaitKind.ResetBreaker => new WaitQuestion(
                $"{work} was paused after several runs in a row with no progress, to save time and money. Let it run again?", why,
            [
                new("Let it run again", item.AndStart ? "It starts again now." : "It can be started again from its card.", WaitAnswerAction.LetItRun),
                new("Leave it paused", "It stays paused, and this question is not asked again unless it is paused again.", WaitAnswerAction.LeavePaused),
            ]),
            // Its words are already the question; its answers are its two buttons.
            WaitKind.WriterWroteNothing => new WaitQuestion(
                item.Text.TrimEnd().EndsWith('?') ? PlainWords.Explain(item.Text)
                    : $"The session that writes the independent test cases wrote nothing for {work}. Run it again?",
                item.Text.TrimEnd().EndsWith('?') ? string.Empty : why,
            [
                new("Run it again", "A fresh session starts and writes independent test cases for the work.", WaitAnswerAction.RunAgain),
                new("Open its card", "Its card shows its runs, what they cost and how each ended.", WaitAnswerAction.OpenCard),
            ]),
            WaitKind.RaiseBudget => new WaitQuestion($"{work} stopped at its spending limit. Raise the limit?", why,
                [new("Change the limit…", "Options opens at the spending limits; start it again once raised.", WaitAnswerAction.ChangeLimit)]),
            WaitKind.KeepInOneProject => new WaitQuestion(
                $"{work} is in {string.Join(" and ", item.Options)}. Which project keeps it?", why,
                [
                    .. item.Options.Select(project => new WaitAnswer($"Keep it in {project}",
                        $"Its rows are taken out of the other project's file, and it shows in {project} only.", WaitAnswerAction.KeepInProject, project)),
                ]),
            _ => throw new ArgumentOutOfRangeException(nameof(item), item.Kind, "Every kind of wait needs its question."),
        };
    }

    private static WaitQuestion Decide(WaitItem item, string why)
    {
        List<WaitAnswer> answers =
        [
            .. item.Options.Select(option => new WaitAnswer(option, $"\"{option}\" is recorded as your decision, and the criterion stops waiting on you.",
                WaitAnswerAction.Choose, option)),
            new(OwnWordsLabel, "Your answer is recorded as your decision, and the criterion stops waiting on you.", WaitAnswerAction.OwnWords),
        ];

        if (item.LaterPhase is null && item.NextPhase is { } next)
        {
            string phase = next.ToString(CultureInfo.InvariantCulture);
            answers.Add(new WaitAnswer($"Not now: ask me when phase {phase} starts", $"It moves under Later until phase {phase} starts.",
                WaitAnswerAction.NotNow, phase));
        }

        return new WaitQuestion(Sentence(item.Question ?? item.Ask), why, answers);
    }

    private static string Why(WaitItem item)
    {
        string said = item.Kind switch
        {
            WaitKind.Decide or WaitKind.Outside => item.Holds is { } holds ? $"Holds up {holds}." : string.Empty,
            WaitKind.Answer when item.InTerminal => $"{PlainWords.Explain(item.Prompt ?? string.Empty)} It does nothing until you answer there.".TrimStart(),
            WaitKind.Answer => "It does nothing until you answer.",
            WaitKind.ConfirmReport => "Nothing it reports is ticked off until you accept or reject it.",
            _ => PlainWords.Explain(item.Text),
        };
        string since = item.Since is { } at ? $" Since {at.ToLocalTime():d MMM HH:mm}." : string.Empty;
        string later = item.LaterPhase is { } phase ? $" Asked for when phase {phase} starts." : string.Empty;

        return (said + since + later).Trim();
    }

    // An ask written before questions were required may be a phrase ("a night to run it"): it is shown with a capital, as
    // written, and Theseus logs it as missing its options.
    private static string Sentence(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.InvariantCulture) + text[1..];
}
