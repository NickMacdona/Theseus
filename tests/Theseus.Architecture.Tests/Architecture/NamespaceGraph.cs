using System.Text.RegularExpressions;

namespace Theseus.Tests.Architecture;

/// <summary>
/// The references between one project's namespaces, read from the source: using directives, names qualified with a
/// namespace (fully, or relative to the enclosing one, as <c>Running.RunMode</c> is written inside Theseus.Model), and
/// a nested namespace's use of its parent's types, which needs neither. It reads syntax only, so an unused using counts:
/// the measure is what the code says it depends on.
/// </summary>
public sealed partial class NamespaceGraph
{
    private readonly string _root;
    private readonly Dictionary<string, HashSet<string>> _types = new(StringComparer.Ordinal);

    /// <summary>Reads every C# file of a project whose namespaces all start with the given root.</summary>
    public NamespaceGraph(string projectFolder, string rootNamespace)
    {
        _root = rootNamespace;
        IReadOnlyList<CSharpCode> files = new ProjectSources(projectFolder).Files;
        List<(string Namespace, CSharpCode File)> declared = [];

        foreach (CSharpCode file in files)
        {
            if (DeclaredNamespace().Match(file.Code) is { Success: true } match)
            {
                string name = match.Groups[1].Value;

                declared.Add((name, file));

                if (!_types.TryGetValue(name, out HashSet<string>? types))
                {
                    types = new HashSet<string>(StringComparer.Ordinal);
                    _types[name] = types;
                }

                foreach (Match type in DeclaredType().Matches(file.Code))
                {
                    types.Add(type.Groups[1].Value);
                }
            }
        }

        SortedSet<NamespaceEdge> edges = [];

        foreach ((string from, CSharpCode file) in declared)
        {
            foreach (string to in References(from, file.Code))
            {
                if (to != from)
                {
                    edges.Add(new NamespaceEdge(Short(from), Short(to)));
                }
            }
        }

        Namespaces = [.. _types.Keys.Select(Short).Order(StringComparer.Ordinal)];
        Edges = [.. edges];
    }

    /// <summary>Every namespace the project declares, without the root.</summary>
    public IReadOnlyList<string> Namespaces { get; }

    /// <summary>Every reference from one namespace to another, without the root, in order.</summary>
    public IReadOnlyList<NamespaceEdge> Edges { get; }

    /// <summary>The namespaces that sit in a cycle with at least one other: those that cannot be taken apart.</summary>
    public IReadOnlyList<string> InCycles()
    {
        return [.. Namespaces.Where(name => Edges.Any(edge => edge.From == name && Reaches(edge.To, name, Edges)))];
    }

    /// <summary>Whether one namespace reaches another by following the given edges.</summary>
    public static bool Reaches(string from, string to, IReadOnlyList<NamespaceEdge> edges)
    {
        HashSet<string> seen = [from];
        Queue<string> waiting = new([from]);

        while (waiting.TryDequeue(out string? at))
        {
            if (at == to)
            {
                return true;
            }

            foreach (NamespaceEdge edge in edges.Where(edge => edge.From == at && seen.Add(edge.To)))
            {
                waiting.Enqueue(edge.To);
            }
        }

        return false;
    }

    private IEnumerable<string> References(string from, string code)
    {
        foreach (Match match in UsingDirective().Matches(code))
        {
            if (Longest(match.Groups[1].Value) is { } target)
            {
                yield return target;
            }
        }

        foreach (Match match in QualifiedName().Matches(code))
        {
            if (Qualified(from, match.Value) is { } target)
            {
                yield return target;
            }
        }

        foreach (string parent in Parents(from))
        {
            if (_types[parent].Any(type => Regex.IsMatch(code, $@"(?<![\w.]){Regex.Escape(type)}\b")))
            {
                yield return parent;
            }
        }
    }

    private string? Qualified(string from, string chain)
    {
        string[] parts = chain.Split('.');

        for (int split = parts.Length - 1; split >= 1; split--)
        {
            string prefix = string.Join('.', parts[..split]);
            string type = parts[split];
            IEnumerable<string> candidates = prefix.StartsWith(_root + ".", StringComparison.Ordinal)
                ? [prefix]
                : [.. Parents(from).Prepend(from).Select(scope => scope + "." + prefix), _root + "." + prefix];

            foreach (string candidate in candidates)
            {
                if (_types.TryGetValue(candidate, out HashSet<string>? types) && types.Contains(type))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private string? Longest(string name) =>
        _types.Keys
            .Where(known => name == known || name.StartsWith(known + ".", StringComparison.Ordinal))
            .MaxBy(known => known.Length);

    private IEnumerable<string> Parents(string name)
    {
        for (int dot = name.LastIndexOf('.'); dot > _root.Length; dot = name.LastIndexOf('.', dot - 1))
        {
            string parent = name[..dot];

            if (_types.ContainsKey(parent))
            {
                yield return parent;
            }
        }
    }

    private string Short(string name) => name.Length == _root.Length ? string.Empty : name[(_root.Length + 1)..];

    [GeneratedRegex(@"^\s*namespace\s+([\w.]+)", RegexOptions.Multiline)]
    private static partial Regex DeclaredNamespace();

    [GeneratedRegex(@"\b(?:class|record|struct|interface|enum)\s+(?:class\s+|struct\s+)?([A-Z]\w*)")]
    private static partial Regex DeclaredType();

    [GeneratedRegex(@"^\s*(?:global\s+)?using\s+(?:static\s+)?(?:\w+\s*=\s*)?([\w.]+)\s*;", RegexOptions.Multiline)]
    private static partial Regex UsingDirective();

    [GeneratedRegex(@"(?<![\w.])[A-Z]\w*(?:\.[A-Z]\w*)+")]
    private static partial Regex QualifiedName();
}
