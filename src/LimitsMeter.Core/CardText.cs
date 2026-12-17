using System.Globalization;

namespace LimitsMeter.Core;

/// <summary>How much the bottom line matters. Caution: the quota ends before its reset.</summary>
public enum NoteKind { None, Caution, Alarm }

/// <summary>What a card says besides the machine itself.</summary>
/// <param name="Faded">The numbers are not fresh: the last polls have failed.</param>
public sealed record CardText(string Title, string Weekly, bool WeeklyLow, string Short, bool ShortLow, bool ShortIdle,
    string WeeklyReset, string ShortReset, string Note, NoteKind Kind, string Pace, bool Faded)
{
    /// <param name="ratio">Part of the week that one full 5-hour quota costs.</param>
    public static CardText For(string title, Service service, ServiceLimits limits, long now, double ratio, TimeZoneInfo? zone = null)
    {
        var row = limits.Now;
        var (note, kind) = NoteFor(service, limits, now, ratio, zone ?? TimeZoneInfo.Local);
        var pace = row.Short > 0 && limits.Pace(now) is >= .05 and { } value ? FormattableString.Invariant($"-{value:0.0}% / MIN") : "";
        return new CardText(title, Percent(row.Weekly), row.Weekly <= 10, Percent(row.Short), row.Short <= 10, limits.Blocked,
            WeeklyLabel(row.WeeklyReset, now, zone), limits.Blocked ? "↑ WEEK" : ShortLabel(row.ShortReset, now),
            note, kind, pace, limits.Age(now) != null);
    }

    private static (string, NoteKind) NoteFor(Service service, ServiceLimits limits, long now, double ratio, TimeZoneInfo zone)
    {
        var row = limits.Now;
        var name = service.ToString().ToUpperInvariant();
        var broken = row.State switch
        {
            ReadingState.Missing => $"{name} IS NOT INSTALLED",
            ReadingState.SignIn => $"{name}: SIGN IN (RIGHT CLICK)",
            ReadingState.Old => $"{name}: UPDATE THE CLI",
            ReadingState.Error => $"{name}: NO DATA",
            _ => null,
        };
        if (broken != null) return (broken, NoteKind.Alarm);
        if (limits.Blocked) return ("WEEKLY LIMIT REACHED", NoteKind.Alarm);
        if (row.Short <= 0) return ("5H EMPTY", NoteKind.Alarm);
        if (limits.Age(now) is { } age) return ($"DATA {age / 60} MIN OLD", NoteKind.Caution);
        var (week, hours) = (limits.WeekEnds(now), limits.ShortEnds(now));
        var forecast = row.Short <= 10 || row.Weekly <= 10 ? NoteKind.Alarm : NoteKind.Caution;
        // Of the two the one that comes first.
        if (hours is { } soon && !(week < soon))
            return ($"5H ENDS ~{Rounded(soon, now, 10, zone):HH:mm}", forecast);
        if (week is { } end)
            return ($"WEEK ENDS ~{Rounded(end, now, 60, zone).ToString("ddd HH:mm", CultureInfo.InvariantCulture).ToUpperInvariant()}",
                forecast);
        if (row.Short <= 10) return ("5H QUOTA LOW", NoteKind.Alarm);
        if (row.Weekly <= 10) return ("WEEKLY QUOTA LOW", NoteKind.Alarm);
        return row.Short - LimitModel.Boiler(row.Weekly, row.Short, ratio) >= LimitModel.Visible
            ? ("WEEK IS THE LIMIT", NoteKind.Caution) : ("", NoteKind.None);
    }

    /// <summary>Local time to the nearest step of minutes, but never in the past.</summary>
    private static DateTime Rounded(long at, long now, int minutes, TimeZoneInfo zone)
    {
        var (time, current, step) = (Local(at, zone), Local(now, zone), TimeSpan.FromMinutes(minutes).Ticks);
        var result = new DateTime((time.Ticks + step / 2) / step * step);
        return result <= current ? result.AddTicks(step) : result;
    }

    private static DateTime Local(long at, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(at), zone).DateTime;

    /// <summary>"--" means no data, not zero.</summary>
    public static string Percent(double? value) => value is { } number ? number.ToString("0.#", CultureInfo.InvariantCulture) + "%" : "--";

    private static string WeeklyLabel(long? reset, long now, TimeZoneInfo? zone) => reset is not { } at ? "--" : at <= now ? "DUE"
        : Local(at, zone ?? TimeZoneInfo.Local).ToString("ddd HH:mm", CultureInfo.InvariantCulture).ToUpperInvariant();

    private static string ShortLabel(long? reset, long now)
    {
        if (reset is not { } at) return "--";
        if (at <= now) return "DUE";
        var minutes = (at - now + 59) / 60;
        return $"{minutes / 60}h {minutes % 60:00}m";
    }
}
