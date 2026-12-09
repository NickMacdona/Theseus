namespace Theseus.Core.Review;

public enum BoardPositionKind
{
    /// <summary>The picked lines stand unchanged at the recorded lines.</summary>
    Current,

    /// <summary>The picked lines stand unchanged at other lines of the file, within <see cref="BoardThreadPosition.MoveWindow"/>.</summary>
    Moved,

    /// <summary>The picked lines are not in the file unchanged, at the recorded lines or near them.</summary>
    Outdated,

    /// <summary>The file is no longer there.</summary>
    FileGone,

    /// <summary>The thread is on lines the change removes, which no later version of the file holds: not judged.</summary>
    RemovedLines,

    /// <summary>The file could not be read, so nothing is claimed.</summary>
    Unknown,
}

/// <param name="StartLine">Where the picked lines are now, for <see cref="BoardPositionKind.Moved"/>.</param>
public sealed record BoardPosition(BoardPositionKind Kind, int? StartLine = null, int? EndLine = null, string? Detail = null)
{
    public bool IsOutdated => Kind is BoardPositionKind.Outdated or BoardPositionKind.FileGone;

    public string Word => Kind switch
    {
        BoardPositionKind.Current => "current",
        BoardPositionKind.Moved => "moved",
        BoardPositionKind.Outdated => "outdated",
        BoardPositionKind.FileGone => "file-gone",
        BoardPositionKind.RemovedLines => "removed-lines",
        _ => "unknown",
    };

    public string Words => Kind switch
    {
        BoardPositionKind.Current => "the code is unchanged",
        BoardPositionKind.Moved => StartLine == EndLine ? $"moved to line {StartLine}" : $"moved to lines {StartLine}-{EndLine}",
        BoardPositionKind.Outdated => "outdated: the code at these lines has changed",
        BoardPositionKind.FileGone => "outdated: the file is no longer there",
        BoardPositionKind.RemovedLines => "on removed lines, which are not followed",
        _ => Detail is { Length: > 0 } ? $"not known: {Detail}" : "not known",
    };
}

/// <summary>
/// Whether a thread's picked lines still stand. The rule, for a thread on the new side: take the
/// text of the picked lines as the snapshot holds them, and the file's lines now (line endings
/// dropped, nothing else normalised). If the file is not there: file gone. If the lines at the
/// recorded numbers equal the picked text exactly: current. Otherwise look for the picked text as
/// one unbroken block starting within <see cref="MoveWindow"/> lines either side of the recorded
/// start; if found, the thread has moved to the nearest such block (the earlier one on a tie).
/// Otherwise it is outdated. A thread on removed lines is not judged.
/// </summary>
public static class BoardThreadPosition
{
    /// <summary>How far, in lines, the picked text is looked for from where it was.</summary>
    public const int MoveWindow = 200;

    /// <param name="currentLines">The file's lines now, or null when the file is not there.</param>
    public static BoardPosition Judge(BoardThread thread, IReadOnlyList<string>? currentLines)
    {
        ArgumentNullException.ThrowIfNull(thread);

        if (thread.Side == BoardSide.Old)
        {
            return new BoardPosition(BoardPositionKind.RemovedLines);
        }

        if (currentLines is null)
        {
            return new BoardPosition(BoardPositionKind.FileGone);
        }

        string[] picked = [.. thread.PickedText];
        int recorded = thread.StartLine - 1;

        if (picked.Length == 0)
        {
            return new BoardPosition(BoardPositionKind.Unknown, Detail: "the thread kept no picked lines");
        }

        if (Stands(currentLines, picked, recorded))
        {
            return new BoardPosition(BoardPositionKind.Current);
        }

        int? nearest = null;
        int first = Math.Max(0, recorded - MoveWindow);
        int last = Math.Min(currentLines.Count - picked.Length, recorded + MoveWindow);

        for (int start = first; start <= last; start++)
        {
            if (Stands(currentLines, picked, start) && (nearest is not { } best || Math.Abs(start - recorded) < Math.Abs(best - recorded)))
            {
                nearest = start;
            }
        }

        return nearest is { } found
            ? new BoardPosition(BoardPositionKind.Moved, found + 1, found + picked.Length)
            : new BoardPosition(BoardPositionKind.Outdated);
    }

    private static bool Stands(IReadOnlyList<string> lines, string[] picked, int start)
    {
        if (start < 0 || start + picked.Length > lines.Count)
        {
            return false;
        }

        for (int index = 0; index < picked.Length; index++)
        {
            if (!string.Equals(lines[start + index], picked[index], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
