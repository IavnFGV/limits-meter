using System.Globalization;
using LimitsMeter.Core;

namespace LimitsMeter.App;

internal enum SimpleStatus { Quiet, Good, Caution, Alarm }

/// <summary>One gauge: levels are percentages of the quota remaining, from left to right.</summary>
internal readonly record struct SimpleGauge(double? Left, string Percent, string Reset, double? Even, double? AtReset);

/// <summary>The compact picture's data, independent of WPF and the widget's refresh cadence.</summary>
internal sealed record SimpleCard(string Name, string Status, SimpleStatus Tone, SimpleGauge Week, SimpleGauge Short, bool Faded)
{
    private static readonly string[] Days = ["вс", "пн", "вт", "ср", "чт", "пт", "сб"];

    public static SimpleCard For(string name, ServiceLimits limits, long now, TimeZoneInfo? zone = null)
    {
        var row = limits.Now;
        if (row.State != ReadingState.Ok)
        {
            var (text, tone) = row.State switch
            {
                ReadingState.Missing => ("Не подключён", SimpleStatus.Quiet),
                ReadingState.SignIn => ("Требуется вход", SimpleStatus.Alarm),
                ReadingState.Old => ("Требуется обновление", SimpleStatus.Alarm),
                _ => ("Нет данных", SimpleStatus.Alarm),
            };
            var empty = Gauge(null, null, now, LimitModel.Week, null);
            return new(name, text, tone, empty, empty, false);
        }

        var age = limits.Age(now);
        var week = age == null ? Predict(row.Weekly, row.WeeklyReset, now) : default;
        var hours = age == null && !limits.Blocked
            ? Predict(row.Short, row.ShortReset, now, limits.Pace(now) ?? 0)
            : default;
        var weekly = Gauge(row.Weekly, row.WeeklyReset, now, LimitModel.Week, week.Left);
        var shorter = Gauge(row.Short, row.ShortReset, now, LimitModel.FiveHours, hours.Left);
        var (status, kind) = Status();
        return new(name, status, kind, weekly, shorter, age != null);

        (string, SimpleStatus) Status()
        {
            if (limits.Blocked) return ("Неделя исчерпана", SimpleStatus.Alarm);
            if (row.Short == 0) return ("5 часов исчерпаны", SimpleStatus.Alarm);
            if (age is { } seconds) return ($"Данные {seconds / 60} мин назад", SimpleStatus.Caution);
            if (Earlier(week.Ends, hours.Ends) is { } end)
                return ($"Кончится ~{When(end, now, zone ?? TimeZoneInfo.Local)}",
                    row.Weekly <= 10 || row.Short <= 10 ? SimpleStatus.Alarm : SimpleStatus.Caution);
            if (row.Weekly == null && row.Short == null) return ("Ожидание данных", SimpleStatus.Quiet);
            if (row.Weekly == null || row.Short == null) return ("Неполные данные", SimpleStatus.Quiet);
            if (week.Left == null || hours.Left == null) return ("Прогноз уточняется", SimpleStatus.Quiet);
            return ("Хватит до сброса", SimpleStatus.Good);
        }
    }

    private static long? Earlier(long? first, long? second) => first is { } a && second is { } b ? Math.Min(a, b) : first ?? second;

    private static SimpleGauge Gauge(double? left, long? reset, long now, long length, double? projected) =>
        new(left, left is > 0 and < .1 ? "<0.1%" : left != null ? CardText.Percent(left) : "—",
            reset != null ? $"↓ {Duration(reset.Value, now)}" : "",
            left != null ? LimitModel.Even(reset, now, length) : null, projected);

    /// <summary>With no recent pace supplied, use the average since the weekly reset.
    /// The 5-hour gauge supplies measured pace while active and zero while idle.</summary>
    private static (double? Left, long? Ends) Predict(double? value, long? reset, long now, double? recentPace = null)
    {
        if (value is not { } left || reset is not { } at || at <= now || at > DateTimeOffset.MaxValue.ToUnixTimeSeconds()) return default;
        var remaining = (double)at - now;
        if (left == 0) return (0, null);
        var rate = recentPace / 60;
        if (rate == null)
        {
            var elapsed = LimitModel.Week - remaining;
            if (elapsed < 12 * 3600 && left < 100) return default;
            rate = left == 100 ? 0 : (100 - left) / elapsed;
        }
        var projected = left - rate.Value * remaining;
        var ends = projected < 0 ? Math.Min(at - 1, now + (long)Math.Ceiling(left / rate.Value)) : (long?)null;
        return (Math.Clamp(projected, 0, left), ends);
    }

    public static string Duration(long reset, long now)
    {
        if (reset <= now) return "скоро";
        var minutes = (long)Math.Ceiling(((double)reset - now) / 60);
        var (days, hours, rest) = (minutes / 1440, minutes / 60 % 24, minutes % 60);
        return days > 0 ? (hours > 0 ? $"{days}д {hours}ч" : $"{days}д")
            : hours > 0 ? (rest > 0 ? $"{hours}ч {rest}м" : $"{hours}ч") : $"{rest}м";
    }

    private static string When(long at, long now, TimeZoneInfo zone)
    {
        var end = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(at), zone);
        var today = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(now), zone);
        var time = end.ToString("HH:mm", CultureInfo.InvariantCulture);
        return end.Date == today.Date ? time : $"{Days[(int)end.DayOfWeek]} {time}";
    }
}
