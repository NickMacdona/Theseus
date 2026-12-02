namespace Theseus.Model.Persistence;

/// <summary>The result of reading a stored file: the text when it was read, and why not when it was unreadable.</summary>
/// <param name="Outcome">Whether the file was missing, read or unreadable.</param>
/// <param name="Text">The file's text, only when it was read.</param>
/// <param name="Problem">Why it could not be read, only when it was unreadable.</param>
public sealed record FileReading(FileReadOutcome Outcome, string? Text, string? Problem);
