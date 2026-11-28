using System.Globalization;

namespace Theseus.Core.Reporting;

/// <summary>How the standup writes times and lists, so every line reads aloud the same way (1.10, criterion 19).</summary>
internal sealed class StandupWords(StandupDay span, TimeZoneInfo zone)
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");

    /// <summary>"at 15:47" in the span, "on Monday 23 November at 15:47" before it.</summary>
    public string At(DateTimeOffset moment)
    {
        var local = TimeZoneInfo.ConvertTime(moment, zone);
        var time = local.ToString("HH:mm", English);

        return moment >= span.From ? $"at {time}" : $"on {local.ToString("dddd d MMMM", English)} at {time}";
    }

    /// <summary>"15:47", for "from 14:23 to 14:50".</summary>
    public string Clock(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, zone).ToString("HH:mm", English);

    /// <summary>"Thursday 26 November".</summary>
    public string Day(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, zone).ToString("dddd d MMMM", English);

    /// <summary>"a", "a and b", "a, b and c".</summary>
    public static string List(IReadOnlyList<string> items) => items.Count switch
    {
        0 => string.Empty,
        1 => items[0],
        _ => $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}",
    };

    /// <summary>The text with a full stop, unless it ends a sentence already.</summary>
    public static string Sentence(string text)
    {
        var trimmed = text.Trim();

        return trimmed.Length == 0 || trimmed[^1] is '.' or '!' or '?' ? trimmed : $"{trimmed}.";
    }

    /// <summary>The first clause of a recorded event, before its colon or semicolon, which is where its long detail starts.</summary>
    public static string Lead(string text)
    {
        var cut = text.IndexOfAny([':', ';']);

        return (cut < 0 ? text : text[..cut]).Trim().TrimEnd('.');
    }

    /// <summary>"1 commit", "3 commits".</summary>
    public static string Count(int count, string one, string many) => count == 1 ? $"1 {one}" : $"{count} {many}";
}
