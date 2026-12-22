namespace LimitsMeter.Core.Pasta;

/// <summary>What the scene knows about one service. Times are minutes until the reset.</summary>
/// <param name="Pace">Percent of the 5-hour quota per minute; null while nobody works.</param>
/// <param name="Age">Seconds since the last good answer when later polls have failed.</param>
public sealed record Portion(double? Week, double? Short, double? WeekLeft, double? ShortLeft, double? Pace, long? Age, double Share)
{
    public bool Known => Week != null || Short != null;
    /// <summary>At this speed the limit ends before its reset, even if there is a reserve now.</summary>
    public bool WeekEnds { get; init; }
    public bool ShortEnds { get; init; }

    public static Portion Of(ServiceLimits limits, long now, double share)
    {
        var row = limits.Now;
        return new(row.Weekly, row.Short, Left(row.WeeklyReset), Left(row.ShortReset), limits.Pace(now), limits.Age(now), share) { WeekEnds = limits.WeekEnds(now) != null, ShortEnds = limits.ShortEnds(now) != null };

        double? Left(long? reset) => reset > now ? (reset - now) / 60.0 : null;
    }
}

/// <summary>Is there enough until the reset? A lack up to 2% is no reason to worry: the services round to whole percents.</summary>
public readonly record struct Balance(int Difference)
{
    public bool Fits => Difference > -3 && !Ends;
    /// <summary>The forecast says that the limit will not last. A reserve does not help then.</summary>
    public bool Ends { get; init; }
    /// <summary>Nothing is spent now, so there is no speed to speak of.</summary>
    public bool Rests { get; init; }
    /// <summary>What to do about it; the percents are in the hint.</summary>
    public string Text => !Fits ? Rests ? "потрачено лишнее" : "слишком быстро" : Difference >= 3 ? "можно быстрее" : "ровно";
}

/// <summary>A counter as at a filling station: the tenths roll, Roll goes from 0 to 1 while Next replaces Tenth.</summary>
public readonly record struct Drum(int Whole, int Tenth, int Next, double Roll);

/// <summary>Decisions of the scene, without time of their own and without drawing.</summary>
public static class Rules
{
    public const double WeekMinutes = LimitModel.Week / 60.0, ShortMinutes = LimitModel.FiveHours / 60.0;

    /// <summary>From top to bottom, the first that fits.</summary>
    public static State StateOf(Portion data) =>
        !data.Known ? State.NoData
        : data.Week <= 0 ? State.WeekOver
        : data.Short <= 0 ? State.ShortOver
        : data.Age >= 120 ? State.Stale
        : data.Pace == null ? State.Idle
        : data.Week <= 10 ? State.LowWeek
        : data.Short <= 10 ? State.LowShort
        : State.Eats;

    public static Shot[][]? Phrases(State state) => state switch
    {
        State.Eats => Script.Eats, State.LowWeek => Script.LowWeek, State.LowShort => Script.LowShort, State.ShortOver => Script.Dry, _ => null,
    };

    public static Tempo TempoOf(double? pace) => Script.Tempos.Last(tempo => tempo.From <= (pace ?? 0));

    /// <summary>What can be eaten now, 0 to 1. There is plenty of pasta while the week covers one whole 5-hour quota.</summary>
    public static (double Pasta, double Sauce) Plate(Portion data) =>
        (data.Week is { } week && data.Share > 0 ? Math.Min(1, week / 100 / data.Share) : 1, (data.Short ?? 100) / 100);

    /// <summary>
    /// The number on the screen between two polls. The services round, so it goes at most .9 below the last answer and waits there.
    /// Zero is shown only when the service itself has said so.
    /// </summary>
    public static double Glide(double shown, double told, double pace, double seconds)
    {
        if (told <= 0) return 0;
        if (told > shown + 1) return Math.Min(told, shown + Math.Max(20, (told - shown) * 2.5) * seconds); // A refill.
        if (shown > told) return Math.Max(told, shown - Math.Max(pace / 60, Math.Max((shown - told) * .8, .15)) * seconds); // Behind.
        return Math.Max(Math.Max(told - .9, .1), shown - pace / 60 * seconds);
    }

    /// <summary>A tenth stands still until the last third of its step, then the drum rolls to the next one.</summary>
    public static Drum DrumOf(double value)
    {
        var tenths = Math.Max(0, value) * 10;
        var now = (int)Math.Ceiling(tenths - 1e-6);
        var (roll, next) = (Math.Clamp((now - tenths - .7) / .3, 0, 1), Math.Max(0, now - 1));
        return new((roll > .5 ? next : now) / 10, now % 10, next % 10, roll);
    }

    /// <summary>Percent that would be left now with an even use until the reset.</summary>
    public static double? Even(double? left, double whole) => left is { } minutes ? Math.Clamp(minutes / whole * 100, 0, 100) : null;

    public static Balance? BalanceOf(double? left, double? even) =>
        left is { } now && even is { } plan ? new((int)Math.Round(now - plan, MidpointRounding.AwayFromZero)) : null;

    /// <summary>The two largest units: "3 дн 10 ч", "2 ч 14 мин", "5 мин".</summary>
    public static string Wait(double? left)
    {
        if (left is not { } value) return "--";
        var minutes = Math.Max(0, (int)Math.Ceiling(value));
        return minutes >= 1440 ? Pair(minutes / 1440, "дн", minutes % 1440 / 60, "ч")
            : minutes >= 60 ? Pair(minutes / 60, "ч", minutes % 60, "мин") : $"{minutes} мин";

        static string Pair(int large, string unit, int small, string part) => $"{large} {unit}" + (small > 0 ? $" {small} {part}" : "");
    }

    public static CostumeInfo CostumeOf(DateTime date)
    {
        var day = (date.Month, date.Day);
        return Script.Costumes.First(item => item.Id == Costume.None || item.Days is var (first, last)
            && (first.CompareTo(last) <= 0 ? day.CompareTo(first) >= 0 && day.CompareTo(last) <= 0 : day.CompareTo(first) >= 0 || day.CompareTo(last) <= 0));
    }

    /// <summary>
    /// Shot number n of a set. A costume with a tool of its own changes the first shot of every second phrase.
    /// Opening: the first shot of a round, always without mistakes, or the rest would not be funny.
    /// </summary>
    public static (Shot Shot, bool Opening) ShotOf(Shot[][] phrases, int n, CostumeInfo costume)
    {
        var total = phrases.Sum(phrase => phrase.Length);
        var (index, turn) = (n % total, n / total * phrases.Length);
        foreach (var phrase in phrases)
        {
            if (index < phrase.Length)
            {
                var eats = phrases == Script.Eats;
                var shot = phrase[index];
                return (eats && index == 0 && turn % 2 == 1 && costume.Tool is { } tool ? shot with { Tool = tool } : shot, eats && n % total == 0);
            }
            index -= phrase.Length;
            turn++;
        }
        throw new InvalidOperationException("An empty set of phrases");
    }

    /// <summary>Taken in turn, never by chance: any frame can be drawn again. The last three need the fastest tempo.</summary>
    public static Glitch[] GlitchesOf(int n, int level)
    {
        var allowed = level > 1 ? 6 : 3;
        return Enumerable.Range(0, level).Select(i => (Glitch)((n * 2 + i * 3) % allowed)).Distinct().ToArray();
    }

    /// <summary>An unknown name, from a newer version or edited by hand, becomes the usual eater of the service.</summary>
    public static string EaterOf(string? chosen, Service service, bool other = false) => Script.Eaters.Any(eater => eater.Id == chosen) ? chosen!
        : service switch { Service.Claude => "shaggy", Service.Codex => "monitor", _ => other ? "frog" : "bat" };
}
