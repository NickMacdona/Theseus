namespace Theseus.Model.Method;

/// <summary>What must be true before work moves past a stage, as its pipeline file says.</summary>
/// <param name="Kind">The file's kind: <c>none</c>, <c>human</c> or <c>evidence</c>, or whatever else it says.</param>
/// <param name="Who">Who passes it, for a human gate.</param>
/// <param name="PassesWhen">When it passes, in the file's words.</param>
public sealed record StageGate(string Kind, string? Who, string? PassesWhen)
{
    /// <summary>No gate.</summary>
    public static StageGate None { get; } = new("none", null, null);

    /// <summary>Whether there is a gate at all.</summary>
    public bool IsGate => !string.Equals(Kind, "none", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a person passes it.</summary>
    public bool IsHuman => string.Equals(Kind, "human", StringComparison.OrdinalIgnoreCase);

    /// <summary>The gate in plain words.</summary>
    public string Words => Kind.ToLowerInvariant() switch
    {
        "none" => "No gate",
        "human" => Who is { Length: > 0 } who && who != "owner" ? $"{Capitalised(who)} accepts" : "The owner accepts",
        "evidence" => "Passes on its record",
        _ => $"A gate of a kind Theseus does not know, '{Kind}'",
    };

    /// <summary>The gate in plain words, with when it passes.</summary>
    public string Sentence => PassesWhen is { Length: > 0 } when ? $"{Words}: {when}" : Words;

    private static string Capitalised(string text) => char.ToUpperInvariant(text[0]) + text[1..];
}
