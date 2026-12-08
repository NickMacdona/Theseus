namespace Theseus.Model.Projects;

/// <summary>What a criterion waits on now: the owner, work, someone named, or no one.</summary>
/// <param name="Objective">Its objective, by number.</param>
/// <param name="Index">Its place there, from 0.</param>
/// <param name="Text">Its text.</param>
/// <param name="Who"><c>owner</c>, <c>work</c>, <c>none</c>, or the name of whoever else.</param>
/// <param name="What">What it waits for; for a person, the question and its answers. Null for no one.</param>
public sealed record WaitingChange(string Objective, int Index, string Text, string Who, string? What)
{
    /// <summary>Whether it waits on no one now.</summary>
    public bool IsNone => Who == "none";

    /// <summary>The wait as its Waiting line says it, without the label; null for no one.</summary>
    public string? Note => Who switch
    {
        "none" => null,
        "owner" or "work" => $"{Who}: {What}",
        _ => $"on {Who}: {What}",
    };
}
