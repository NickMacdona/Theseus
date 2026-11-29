namespace Theseus.App.ViewModels;

/// <summary>What the standup window does outside itself, passed in so a test sees each without a clipboard or a dialog.</summary>
/// <param name="Copy">Puts text on the clipboard.</param>
/// <param name="ChooseFile">Asks where to save, suggesting a file name in the reports folder; null when cancelled.</param>
/// <param name="Write">Writes text to a file.</param>
/// <param name="Reveal">Opens a folder.</param>
/// <param name="Open">Opens a link.</param>
public sealed record StandupActions(
    Action<string> Copy,
    Func<string, string?> ChooseFile,
    Action<string, string> Write,
    Action<string> Reveal,
    Action<string> Open);
