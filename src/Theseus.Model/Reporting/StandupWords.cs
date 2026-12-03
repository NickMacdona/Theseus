using System.Globalization;

namespace Theseus.Model.Reporting;

/// <summary>How the standup writes times and lists, so every line reads aloud the same way (1.10, criterion 19).</summary>
internal sealed class StandupWords(StandupDay span, TimeZoneInfo zone)
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");

    /// <summary>
    /// "at 15:47" on the day of the standup, or on the day before it when the span is just those two days; "on Friday at
    /// 15:47" elsewhere in a longer span (Monday's covers the weekend), so two days' times are never mistaken for one;
    /// "on Monday 23 November at 15:47" before the span.
    /// </summary>
    public string At(DateTimeOffset moment) => $"{OnDay(moment)}at {Time(moment)}";

    /// <summary>"15:47", "Friday 15:47" or "Monday 23 November 15:47", by the same rule, for "from 14:23 to 14:50".</summary>
    public string Clock(DateTimeOffset moment) =>
        OnDay(moment) is { Length: > 0 } day ? $"{day["on ".Length..]}{Time(moment)}" : Time(moment);

    /// <summary>"15:47", with no day.</summary>
    public string Time(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, zone).ToString("HH:mm", English);

    private string OnDay(DateTimeOffset moment)
    {
        DateTimeOffset local = TimeZoneInfo.ConvertTime(moment, zone);
        DateOnly date = DateOnly.FromDateTime(local.DateTime);

        if (moment < span.From)
        {
            return $"on {local.ToString("dddd d MMMM", English)} ";
        }

        return date == span.Day || (date == span.Since && span.Since == span.Day.AddDays(-1)) ? string.Empty : $"on {local.ToString("dddd", English)} ";
    }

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
        string trimmed = text.Trim();

        return trimmed.Length == 0 || trimmed[^1] is '.' or '!' or '?' ? trimmed : $"{trimmed}.";
    }

    /// <summary>The first clause of a recorded event, before its colon or semicolon, which is where its long detail starts.</summary>
    public static string Lead(string text)
    {
        int cut = text.IndexOfAny([':', ';']);

        return (cut < 0 ? text : text[..cut]).Trim().TrimEnd('.');
    }

    /// <summary>"1 commit", "3 commits".</summary>
    public static string Count(int count, string one, string many) => count == 1 ? $"1 {one}" : $"{count} {many}";
}
