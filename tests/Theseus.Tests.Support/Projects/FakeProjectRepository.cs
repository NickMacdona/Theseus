using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>A project repository whose reads come from a function and which counts them; it writes nothing.</summary>
public sealed class FakeProjectRepository(Func<string, IReadOnlyList<ProjectFileReading>> readAll) : IProjectRepository
{
    private int _wholeReads;
    private int _singleReads;

    /// <summary>How many times the whole folder was read.</summary>
    public int WholeReads => Volatile.Read(ref _wholeReads);

    /// <summary>How many times one project was read alone.</summary>
    public int SingleReads => Volatile.Read(ref _singleReads);

    /// <inheritdoc />
    public IReadOnlyList<ProjectFileReading> ReadAll(string? projectsFolder)
    {
        Interlocked.Increment(ref _wholeReads);

        return projectsFolder is null ? [] : readAll(projectsFolder);
    }

    /// <inheritdoc />
    public ProjectFileReading? Read(string projectsFolder, string name)
    {
        Interlocked.Increment(ref _singleReads);

        return readAll(projectsFolder).FirstOrDefault(reading => string.Equals(reading.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public bool IsCurrent(ProjectFileReading reading) => true;

    /// <inheritdoc />
    public string Apply(ProjectFileReading reading, Func<string, string> edit) =>
        throw new NotSupportedException("the fake repository writes nothing");
}
