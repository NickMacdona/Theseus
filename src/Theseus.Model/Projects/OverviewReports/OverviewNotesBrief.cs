namespace Theseus.Model.Projects;

/// <summary>The fixed brief a session is given to write, or refresh, the prose of a project's overview report.</summary>
public sealed class OverviewNotesBrief
{
    private readonly string _project;
    private readonly string _notes;
    private readonly OverviewSnapshot _now;

    /// <summary>Creates the brief for a project.</summary>
    /// <param name="project">The project's title.</param>
    /// <param name="notes">The full path of its <c>overview\notes.md</c>.</param>
    /// <param name="now">The records the prose will rest on, as they stand now.</param>
    public OverviewNotesBrief(string project, string notes, OverviewSnapshot now)
    {
        _project = project ?? throw new ArgumentNullException(nameof(project));
        _notes = notes ?? throw new ArgumentNullException(nameof(notes));
        _now = now ?? throw new ArgumentNullException(nameof(now));
    }

    /// <summary>The brief's text.</summary>
    public string Text =>
        $"Write the prose of {_project}'s overview report into {_notes}, replacing what is there. Read the project file, "
        + "its reports and its records first. Write for a reader new to the project, in plain words, and change no other "
        + "file.\n\n"
        + "The file has exactly these parts, in this order:\n\n"
        + "# Overview notes\n\n"
        + "Written: <today, as yyyy-mm-dd>\n\n"
        + $"## {OverviewNotes.FitsIn}\n\n"
        + "What the project is for, who it serves, what it depends on and what depends on it, and the other projects and "
        + "systems around it. Add a Mermaid diagram if it makes the picture clearer. End each paragraph with the records it "
        + "rests on, such as (project file, Repos) or (decision of 2026-11-25).\n\n"
        + $"## {OverviewNotes.InShort}\n\n"
        + "The project's design decisions grouped by theme, one bullet each, each naming the dated decision rows or the "
        + "reports it rests on. Say where a design choice is held only in a report and not in the Decisions table.\n\n"
        + $"## {OverviewNotes.SnapshotHeading}\n\n"
        + "```json\n" + _now.ToJson() + "\n```\n\n"
        + "Copy the snapshot above exactly: it is what the report compares with the records later, to say when your prose "
        + "has fallen behind.";
}
