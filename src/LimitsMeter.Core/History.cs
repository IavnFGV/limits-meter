using System.Globalization;
using System.Text;

namespace LimitsMeter.Core;

public readonly record struct HistorySample(long At, Reading Reading);

/// <summary>Local append-only records, indexed by service in memory. Used on the meter's dispatcher.</summary>
public sealed class History
{
    private const long ShareSpan = 30 * 86400;
    /// <summary>Whole percents are coarse: before this much is used, the answer would be a guess.</summary>
    private const double EnoughShort = 50, EnoughWeekly = 8;
    private readonly string? path;
    private sealed class Series
    {
        public readonly List<HistorySample> Rows = [];
        public readonly IReadOnlyList<HistorySample> View;
        public readonly Queue<(long From, double Weekly, double Short)> Deltas = new();
        public HistorySample? LastPair;
        public double Weekly, Short;
        public Series() => View = Rows.AsReadOnly();
    }

    private readonly Series[] subjects = [new(), new()];

    /// <summary>A new distinct reading was recorded for this service.</summary>
    public event Action<Service>? Changed;

    /// <summary>Ordered, read-only view of the records, without rereading the file.</summary>
    public IReadOnlyList<HistorySample> Samples(Service service) => subjects[(int)service].View;

    /// <param name="path">Null: nothing is written.</param>
    public History(string? path, long now)
    {
        this.path = path;
        if (path == null) return;
        try
        {
            if (!File.Exists(path)) return;
            foreach (var line in File.ReadLines(path))
                if (Parse(line) is { } parsed)
                    subjects[(int)parsed.Service].Rows.Add(parsed.Sample);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        foreach (var series in subjects)
        {
            for (var i = 1; i < series.Rows.Count; i++)
            {
                if (series.Rows[i - 1].At <= series.Rows[i].At) continue;
                // Stable ordering also works after a clock correction or multiple records in one second.
                var ordered = series.Rows.OrderBy(row => row.At).ToArray();
                series.Rows.Clear();
                series.Rows.AddRange(ordered);
                break;
            }
            Recount(series, now);
        }
    }

    /// <summary>Part of the week that one full 5-hour quota costs, or null while too little has been used.</summary>
    public double? Share(Service service)
    {
        var series = subjects[(int)service];
        return series.Short >= EnoughShort && series.Weekly >= EnoughWeekly
            ? Math.Clamp(series.Weekly / series.Short, .02, 1) : null;
    }

    public void Add(Service service, Reading row, long now)
    {
        if (row.State != ReadingState.Ok || !ValidTime(now)) return;
        row = new Reading(Percent(row.Weekly), Time(row.WeeklyReset), Percent(row.Short), Time(row.ShortReset), State: ReadingState.Ok);
        if (row.Weekly == null && row.Short == null) return;
        if (row.Weekly == null) row = row with { WeeklyReset = null };
        if (row.Short == null) row = row with { ShortReset = null };
        var series = subjects[(int)service];
        var i = series.Rows.Count == 0 || series.Rows[^1].At <= now ? series.Rows.Count : LowerBound(series.Rows, now + 1);
        if (i > 0 && series.Rows[i - 1].Reading is { } before && (before.Weekly, before.Short) == (row.Weekly, row.Short)
            && !NewReset(before.WeeklyReset, row.WeeklyReset) && !NewReset(before.ShortReset, row.ShortReset))
        {
            TrimShare(series, now);
            return;
        }
        var sample = new HistorySample(now, row);
        series.Rows.Insert(i, sample);
        if (i == series.Rows.Count - 1)
        {
            TrimShare(series, now);
            Count(series, sample);
        }
        else Recount(series, now);
        if (path != null) Append(path, service, sample);
        Changed?.Invoke(service);
    }

    private static void Append(string path, Service service, HistorySample sample)
    {
        try
        {
            var folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            using var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            // Recover from a partial tail without rewriting or consuming the next valid record.
            var separate = file.Length > 0 && file.Seek(-1, SeekOrigin.End) >= 0 && file.ReadByte() != '\n';
            var row = sample.Reading;
            file.Write(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture,
                $"{(separate ? "\n" : "")}{sample.At},{service},{row.Weekly},{row.WeeklyReset},{row.Short},{row.ShortReset}\n")));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // The widget works without it.
    }

    private static void Recount(Series series, long now)
    {
        series.Deltas.Clear();
        series.LastPair = null;
        (series.Weekly, series.Short) = (0, 0);
        for (var i = LowerBound(series.Rows, now - ShareSpan); i < series.Rows.Count && series.Rows[i].At <= now + 86400; i++)
            Count(series, series.Rows[i]);
    }

    private static void TrimShare(Series series, long now)
    {
        var cutoff = now - ShareSpan;
        if (series.LastPair is { } last && last.At < cutoff) series.LastPair = null;
        while (series.Deltas.TryPeek(out var delta) && delta.From < cutoff)
        {
            series.Weekly -= delta.Weekly;
            series.Short -= delta.Short;
            series.Deltas.Dequeue();
        }
        if (series.Deltas.Count == 0) (series.Weekly, series.Short) = (0, 0);
    }

    private static void Count(Series series, HistorySample current)
    {
        var row = current.Reading;
        if (row.Weekly is not { } newWeek || row.Short is not { } newHours) return;
        var prior = series.LastPair;
        series.LastPair = current;
        // Only inside the same two windows. With the 5-hour quota at zero the week is spent by something else.
        if (prior is not { Reading: { Weekly: { } week, Short: > 0 and { } hours } before, At: var at }
            || newWeek > week || newHours > hours || Later(before.WeeklyReset, row.WeeklyReset)
            || Later(before.ShortReset, row.ShortReset) || current.At >= before.WeeklyReset || current.At >= before.ShortReset) return;
        if (newWeek == week && newHours == hours) return;
        series.Deltas.Enqueue((at, week - newWeek, hours - newHours));
        series.Weekly += week - newWeek;
        series.Short += hours - newHours;
    }

    internal static int LowerBound(IReadOnlyList<HistorySample> rows, long at)
    {
        var left = 0;
        var right = rows.Count;
        while (left < right)
        {
            var mid = left + (right - left) / 2;
            if (rows[mid].At < at) left = mid + 1;
            else right = mid;
        }
        return left;
    }

    internal static bool Later(long? before, long? after) => after > before + LimitModel.Jitter;
    private static bool NewReset(long? before, long? after) => after != null && (before == null || Math.Abs(after.Value - before.Value) > LimitModel.Jitter);
    private static bool ValidTime(long at) => at is >= 0 and <= 253402300799;
    private static long? Time(long? at) => at is { } value && ValidTime(value) ? at : null;
    private static double? Percent(double? value) => value is >= 0 and <= 100 ? value : null;

    private static (Service Service, HistorySample Sample)? Parse(string line)
    {
        var parts = line.Split(',');
        if (parts.Length != 6 || !long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var at) || !ValidTime(at)
            || !Enum.TryParse<Service>(parts[1], out var service) || !Enum.IsDefined(service)
            || !ReadPercent(parts[2], out var week) || !ReadPercent(parts[4], out var hours) || (week == null && hours == null)) return null;
        return (service, new(at, new Reading(week, week == null ? null : ReadTime(parts[3]), hours, hours == null ? null : ReadTime(parts[5]), State: ReadingState.Ok)));

        static bool ReadPercent(string text, out double? value)
        {
            value = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? Percent(parsed) : null;
            return value != null || text.Length == 0;
        }
        static long? ReadTime(string text) => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? Time(value) : null;
    }
}
