namespace Theseus.Model.Method;

/// <summary>A map read from the method's YAML: its keys in file order, each value a string, a list or another map.</summary>
/// <param name="Line">The line its first key is on.</param>
/// <param name="Entries">Its keys and values.</param>
public sealed record YamlMap(int Line, IReadOnlyList<KeyValuePair<string, object?>> Entries)
{
    /// <summary>The value under a key, or null when it is not there.</summary>
    public object? this[string key] => Entries.FirstOrDefault(entry => entry.Key == key).Value;

    /// <summary>The text under a key, or null when it is missing or not text.</summary>
    public string? Text(string key) => this[key] as string;

    /// <summary>The list under a key, a single value read as a list of one, or empty.</summary>
    public IReadOnlyList<object?> List(string key) => this[key] switch
    {
        IReadOnlyList<object?> list => list,
        null => [],
        object single => [single],
    };
}
