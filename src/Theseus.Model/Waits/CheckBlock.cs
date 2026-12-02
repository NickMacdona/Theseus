namespace Theseus.Model.Waits;

/// <summary>What keeps a build's independent check from running, where the owner's own pause or stop is the cause (1.6b).</summary>
public enum CheckBlock
{
    /// <summary>Neither: the way on depends on why, such as a folder not yet chosen.</summary>
    None,

    /// <summary>The project is stopped, so Theseus starts no checks.</summary>
    ProjectStopped,

    /// <summary>The session that writes the independent test cases is paused by the owner.</summary>
    WriterPaused,
}
