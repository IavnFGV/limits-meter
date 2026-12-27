using System.Globalization;

namespace LimitsMeter.Core;

/// <summary>How much the bottom line matters. Caution: the quota ends before its reset.</summary>
public enum NoteKind { None, Caution, Alarm }

/// <summary>What a card says besides the machine itself.</summary>
/// <param name="WeeklyLeft">Time until the weekly reset; empty when it is not known or has just come.</param>
/// <param name="Faded">The numbers are not fresh: the last polls have failed.</param>
public sealed record CardText(string Title, string Weekly, bool WeeklyLow, string Short, bool ShortLow, bool ShortIdle,
    string WeeklyLeft, string WeeklyReset, string ShortReset, string Note, NoteKind Kind, string Pace, bool Faded)
{
    private static readonly string[] Days = ["вс", "пн", "вт", "ср", "чт", "пт", "сб"];

    /// <param name="ratio">Part of the week that one full 5-hour quota costs.</param>
    public static CardText For(string title, Service service, ServiceLimits limits, long now, double ratio, TimeZoneInfo? zone = null)
    {
        var row = limits.Now;
        var (note, kind) = NoteFor(service, limits, now, ratio, zone ?? TimeZoneInfo.Local);
        var pace = row.Short > 0 && limits.Pace(now) is >= .05 and { } value ? FormattableString.Invariant($"-{value:0.0}%/мин") : "";
        return new CardText(title, Percent(row.Weekly), row.Weekly <= 10, Percent(row.Short), row.Short <= 10, limits.Blocked,
            row.WeeklyReset > now ? Duration(row.WeeklyReset.Value, now) : "", WeeklyLabel(row.WeeklyReset, now, zone), limits.Blocked ? "↑ неделя" : ShortLabel(row.ShortReset, now),
            note, kind, pace, limits.Age(now) != null);
    }

    private static (string, NoteKind) NoteFor(Service service, ServiceLimits limits, long now, double ratio, TimeZoneInfo zone)
    {
        var row = limits.Now;
        var broken = row.State switch
        {
            ReadingState.Missing => $"{service} не подключён",
            ReadingState.SignIn => $"{service}: войдите, нажмите здесь",
            ReadingState.Old => $"{service}: обновите программу",
            ReadingState.Error => $"{service}: нет данных",
            ReadingState.Stranger => $"{service}: аккаунт сменился",
            _ => null,
        };
        // One program is enough, so a missing one is not an alarm.
        if (broken != null) return (broken, row.State == ReadingState.Missing ? NoteKind.None : NoteKind.Alarm);
        if (limits.Blocked) return ("Лимит недели исчерпан", NoteKind.Alarm);
        if (row.Short <= 0) return ("Лимит 5 часов исчерпан", NoteKind.Alarm);
        if (limits.Age(now) is { } age) return ($"Данные {Ago(age)} назад", NoteKind.Caution);
        var (week, hours) = (limits.WeekEnds(now), limits.ShortEnds(now));
        var forecast = row.Short <= 10 || row.Weekly <= 10 ? NoteKind.Alarm : NoteKind.Caution;
        // Of the two the one that comes first.
        if (hours is { } soon && !(week < soon))
            return ($"Лимит 5 ч сработает ~{Rounded(soon, now, 10, zone):HH:mm}", forecast);
        if (week is { } end)
            return ($"Лимит недели сработает ~{Day(Rounded(end, now, 60, zone))}", forecast);
        if (row.Short <= 10) return ("Лимит 5 часов на исходе", NoteKind.Alarm);
        if (row.Weekly <= 10) return ("Лимит недели на исходе", NoteKind.Alarm);
        return row.Short - LimitModel.Boiler(row.Weekly, row.Short, ratio) >= LimitModel.Visible
            ? ("Неделя кончится раньше 5 часов", NoteKind.Caution) : ("", NoteKind.None);
    }

    public static string Ago(long seconds) => seconds < 7200 ? $"{seconds / 60} мин" : seconds < 172800 ? $"{seconds / 3600} ч" : $"{seconds / 86400} дн";

    /// <param name="tanks">The words of the steam engine. The pasta has other vessels, and the day of the reset is told only here.</param>
    public static string? Hint(ServiceLimits limits, long now, bool weekly, double ratio, bool tanks = true, TimeZoneInfo? zone = null, bool day = false)
    {
        var row = limits.Now;
        if ((weekly ? row.Weekly : row.Short) is not { } left) return null;
        var lines = new List<string> { $"{(weekly ? "Лимит недели" : "Лимит 5 часов")}: осталось {Percent(left)}." };
        var even = weekly ? LimitModel.Even(row.WeeklyReset, now, LimitModel.Week) : LimitModel.Even(row.ShortReset, now, LimitModel.FiveHours);
        if (even is { } line)
        {
            var ends = (weekly ? limits.WeekEnds(now) : limits.ShortEnds(now)) != null;
            var (plan, reserve) = (Math.Round(line), Math.Round(left) - Math.Round(line));
            lines.Add($"{(tanks ? "Пунктир" : "Черта со стрелками")}: при ровном расходе оставалось бы {plan:0}%.");
            lines.Add(reserve > 0 ? $"Запас {reserve:0}%{(ends ? ", но при таком темпе лимит кончится раньше сброса" : reserve >= 3 ? ": можно быстрее" : "")}." : reserve < 0 ? $"Перерасход {-reserve:0}%{(reserve <= -3 ? ": слишком быстро" : "")}." : "Расход точно по графику.");
        }
        if ((day || !tanks) && weekly && row.WeeklyReset > now) lines.Add($"Сброс: {WeeklyLabel(row.WeeklyReset, now, zone)}.");
        if (!tanks) return string.Join("\n", lines);
        if (weekly && ratio is >= .04 and < 1) lines.Add("Одно деление справа: один полный котёл на 5 часов.");
        if (!weekly && LimitModel.Boiler(row.Weekly, left, ratio) is { } water && left - water >= LimitModel.Visible)
            lines.Add($"Воды меньше, чем {Percent(left)}: недельного лимита хватит только на {Math.Round(water):0}%.");
        return string.Join("\n", lines);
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

    /// <summary>The two largest units: days and hours, then hours and minutes.</summary>
    public static string Duration(long reset, long now)
    {
        if (reset <= now) return "скоро";
        var minutes = (long)Math.Ceiling(((double)reset - now) / 60);
        var (days, hours, rest) = (minutes / 1440, minutes / 60 % 24, minutes % 60);
        return days > 0 ? (hours > 0 ? $"{days}д {hours}ч" : $"{days}д")
            : hours > 0 ? (rest > 0 ? $"{hours}ч {rest}м" : $"{hours}ч") : $"{rest}м";
    }

    private static string WeeklyLabel(long? reset, long now, TimeZoneInfo? zone) => reset is not { } at ? "--" : at <= now ? "вот-вот"
        : Day(Local(at, zone ?? TimeZoneInfo.Local));

    private static string Day(DateTime time) => $"{Days[(int)time.DayOfWeek]} {time:HH:mm}";

    private static string ShortLabel(long? reset, long now)
    {
        if (reset is not { } at) return "--";
        if (at <= now) return "вот-вот";
        var minutes = (at - now + 59) / 60;
        return $"{minutes / 60}ч {minutes % 60:00}м";
    }
}
