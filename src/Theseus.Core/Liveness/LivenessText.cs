using System.Globalization;

namespace Theseus.Core.Liveness;

/// <summary>How durations and instants are written for the owner. Whole minutes, rounded down, so a line changes at most once a minute.</summary>
public static class LivenessText
{
    public static string Duration(TimeSpan span)
    {
        if (span < TimeSpan.FromMinutes(1))
        {
            return "<1m";
        }

        long minutes = (long)span.TotalMinutes;

        if (minutes < 60)
        {
            return $"{minutes}m";
        }

        long hours = minutes / 60;
        long rest = minutes % 60;

        return rest == 0 ? $"{hours}h" : $"{hours}h {rest}m";
    }

    public static string Ago(TimeSpan span) => span < TimeSpan.FromMinutes(1) ? "just now" : $"{Duration(span)} ago";

    public static string SleepNotice(SleepInterval sleep, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(sleep);
        ArgumentNullException.ThrowIfNull(zone);

        DateTime start = TimeZoneInfo.ConvertTime(sleep.StartUtc, zone).DateTime;
        DateTime end = TimeZoneInfo.ConvertTime(sleep.EndUtc, zone).DateTime;
        string format = start.Date == end.Date ? "HH:mm" : "ddd HH:mm";

        return $"The machine was asleep for {Duration(sleep.Duration)} ({start.ToString(format, CultureInfo.InvariantCulture)} to {end.ToString(format, CultureInfo.InvariantCulture)}).";
    }
}
