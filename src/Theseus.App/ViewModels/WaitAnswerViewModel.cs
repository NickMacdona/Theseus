using System.Windows.Input;

namespace Theseus.App.ViewModels;

/// <summary>One answer on a wait's row: its outcome as the button's words, and what happens next (1.6b).</summary>
/// <param name="Label">The button's words, such as "Let it run again".</param>
/// <param name="Then">What happens once it is pressed: the tooltip and the button's help text.</param>
/// <param name="Command">What it does.</param>
/// <param name="IsOwnWords">
/// Whether it is answering in his own words, which is drawn as a smaller link below the other answers: a last resort (Nigel,
/// 2026-12-02).
/// </param>
public sealed record WaitAnswerViewModel(string Label, string Then, ICommand Command, bool IsOwnWords = false);
