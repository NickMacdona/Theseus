namespace Theseus.Model.Waits;

/// <summary>
/// One answer to a wait, as the button on its row says it: labelled with the outcome, never a generic verb (1.6b, Nigel
/// 2026-11-27: "The buttons are confusing and it isn't obvious how to move forward").
/// </summary>
/// <param name="Label">The button's words, such as "Let it run again".</param>
/// <param name="Then">What happens once it is pressed, in one sentence.</param>
/// <param name="Action">What it does.</param>
/// <param name="Value">The option's words, for <see cref="WaitAnswerAction.Choose"/>; the phase, for <see cref="WaitAnswerAction.NotNow"/>.</param>
public sealed record WaitAnswer(string Label, string Then, WaitAnswerAction Action, string? Value = null);
