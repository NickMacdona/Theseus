namespace Theseus.Model.Projects;

/// <summary>An edit to a project file that cannot be made as asked; its message says why, for the owner.</summary>
public sealed class ProjectEditRefusedException : Exception
{
    /// <summary>Refuses an edit the file cannot take, saying why.</summary>
    public ProjectEditRefusedException(string message)
        : base(message)
    {
    }

    /// <summary>Refuses a change the project would not make.</summary>
    public ProjectEditRefusedException(ProjectRefusal refusal)
        : base(new ProjectRefusalWords(refusal).Text)
    {
        Refusal = refusal;
    }

    /// <summary>Why the project would not make the change; null for an edit the file could not take.</summary>
    public ProjectRefusal? Refusal { get; }
}
