namespace Theseus.Model.Persistence;

/// <summary>
/// What reading a stored file found. Missing and unreadable are never the same answer: a file that exists but could not
/// be read is real data that the next save must not replace with nothing (Nigel, 2026-12-01).
/// </summary>
public enum FileReadOutcome
{
    /// <summary>There is no file: nothing has been saved yet.</summary>
    Missing,

    /// <summary>The file was read whole.</summary>
    Read,

    /// <summary>The file is there but could not be read, or what it holds could not be understood.</summary>
    Unreadable,
}
