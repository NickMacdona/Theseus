using System.Text.RegularExpressions;

namespace Theseus.Tests.Windows;

/// <summary>
/// The binding errors the window tests already raised when they began to fail on one, kept in KnownBindingErrors.txt so
/// that a new one fails while these are put right. Nearly all are test fakes lacking a property the real view model
/// has; the rest are the application's own markup. An entry is the error's kind and where it happened, without the
/// hash codes and element names that differ from run to run.
/// </summary>
public sealed partial class KnownBindingErrors
{
    private readonly HashSet<string> _known;

    /// <summary>Reads the list from its file.</summary>
    public KnownBindingErrors(string path)
    {
        _known = [.. File.ReadAllLines(path)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))];
    }

    /// <summary>Every entry on the list.</summary>
    public IReadOnlyCollection<string> Entries => _known;

    /// <summary>Whether the error WPF traced is one already on the list.</summary>
    public bool Contains(string message) => _known.Contains(KeyOf(message));

    /// <summary>The list entry for a traced error, or the message itself when it is of a kind not recognised.</summary>
    public static string KeyOf(string message)
    {
        if (Missing().Match(message) is { Success: true } missing)
        {
            return $"missing | {missing.Groups["type"].Value}.{missing.Groups["property"].Value}";
        }

        if (NoSource().Match(message) is { Success: true } noSource)
        {
            return $"no source | {noSource.Groups["element"].Value}.{noSource.Groups["path"].Value}";
        }

        if (Invalid().Match(message) is { Success: true } invalid)
        {
            return $"invalid value | {invalid.Groups["item"].Value}.{invalid.Groups["path"].Value} -> {invalid.Groups["property"].Value}";
        }

        return message;
    }

    [GeneratedRegex(@"^BindingExpression path error: '(?<property>[^']+)' property not found on 'object' ''(?<type>[^']+)'")]
    private static partial Regex Missing();

    [GeneratedRegex(@"^Cannot find source for binding with reference .*BindingExpression:Path=(?<path>[^;]+);.*target element is '(?<element>[^']+)'")]
    private static partial Regex NoSource();

    [GeneratedRegex(@"^Value produced by BindingExpression is not valid for target property\..*Path=(?<path>[^;]+); DataItem='(?<item>[^']+)'.*target property is '(?<property>[^']+)'")]
    private static partial Regex Invalid();
}
