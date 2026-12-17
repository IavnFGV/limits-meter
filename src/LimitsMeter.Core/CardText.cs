using System.Globalization;

namespace LimitsMeter.Core;

/// <summary>What a card says besides the machine itself.</summary>
public sealed record CardText(string Title, string Weekly, bool WeeklyLow, string Short, bool ShortLow, bool ShortIdle,
    string WeeklyReset, string ShortReset, string Note, bool Warning)
{
    public static CardText For(string title, Service service, ServiceLimits limits, long now, TimeZoneInfo? zone = null)
    {
        var row = limits.Now;
        var name = service.ToString().ToUpperInvariant();
        var warning = row.State switch
        {
            ReadingState.Missing => $"{name} IS NOT INSTALLED",
            ReadingState.SignIn => $"{name}: SIGN IN (RIGHT CLICK)",
            ReadingState.Old => $"{name}: UPDATE THE CLI",
            ReadingState.Error => $"{name}: NO DATA",
            _ => limits.Blocked ? "WEEKLY LIMIT REACHED" : row.Short <= 10 ? "5H QUOTA LOW" : row.Weekly <= 10 ? "WEEKLY QUOTA LOW" : null,
        };
        return new CardText(title, Percent(row.Weekly), row.Weekly <= 10, Percent(row.Short), row.Short <= 10, limits.Blocked,
            WeeklyLabel(row.WeeklyReset, now, zone), limits.Blocked ? "HOLD" : ShortLabel(row.ShortReset, now),
            warning ?? PaceLabel(limits, now), warning != null);
    }

    /// <summary>"--" means no data, not zero.</summary>
    public static string Percent(double? value) => value is { } number ? number.ToString("0.#", CultureInfo.InvariantCulture) + "%" : "--";

    private static string WeeklyLabel(long? reset, long now, TimeZoneInfo? zone) => reset is not { } at ? "--" : at <= now ? "DUE"
        : TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(at), zone ?? TimeZoneInfo.Local)
            .ToString("ddd HH:mm", CultureInfo.InvariantCulture).ToUpperInvariant();

    private static string ShortLabel(long? reset, long now)
    {
        if (reset is not { } at) return "--";
        if (at <= now) return "DUE";
        var minutes = (at - now + 59) / 60;
        return $"{minutes / 60}h {minutes % 60:00}m";
    }

    private static string PaceLabel(ServiceLimits limits, long now) => limits.Pace(now) is not { } pace ? ""
        : (limits.Working(now) ? "WORKING  " : "") + (pace >= .05 ? FormattableString.Invariant($"-{pace:0.0}% / MIN") : "");
}
