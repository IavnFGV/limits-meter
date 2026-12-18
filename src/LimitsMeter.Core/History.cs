using System.Globalization;
using System.Text;

namespace LimitsMeter.Core;

public readonly record struct HistorySample(long At, Reading Reading);

/// <summary>Local append-only records, indexed by service and account in memory. Used on the meter's dispatcher.</summary>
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

    /// <summary>One series per (service, account). Old records without an account are kept under a null account.</summary>
    private readonly Dictionary<(Service Service, string? Account), Series> subjects = [];
    private readonly Dictionary<Service, IReadOnlyList<HistorySample>> combined = [];
    private readonly Dictionary<Service, int> legacyCounts = [];

    /// <summary>A new distinct reading was recorded for this service and account.</summary>
    public event Action<Service, string?>? Changed;

    /// <summary>Ordered, read-only records of one service and account, without rereading the file.</summary>
    public IReadOnlyList<HistorySample> Samples(Service service, string? account = null)
    {
        if (subjects.TryGetValue((service, account), out var series)) return series.View;
        return [];
    }

    /// <summary>All records for a service in chronological order, including records without an account.</summary>
    public IReadOnlyList<HistorySample> AllSamples(Service service)
    {
        if (combined.TryGetValue(service, out var rows)) return rows;
        var series = subjects.Where(pair => pair.Key.Service == service).Select(pair => pair.Value).ToArray();
        return series.Length switch
        {
            0 => [],
            1 => series[0].View,
            _ => combined[service] = Array.AsReadOnly(series.SelectMany(item => item.Rows).OrderBy(row => row.At).ToArray()),
        };
    }

    /// <summary>All series for one service, including null when the account could not be determined.</summary>
    public IReadOnlyList<string?> Accounts(Service service) =>
        subjects.Keys.Where(key => key.Service == service).Select(key => key.Account).ToArray();

    /// <param name="path">Null: nothing is written.</param>
    public History(string? path, long now)
    {
        this.path = path;
        if (path == null) return;
        try
        {
            if (!File.Exists(path)) return;
            Load(File.ReadAllLines(path), now);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public int LegacyCount(Service service) => legacyCounts.GetValueOrDefault(service);

    /// <summary>Assigns only pre-upgrade rows. Replaces the file atomically and leaves an exact backup.</summary>
    public (int Count, string? Backup) AssignLegacyAccounts(IReadOnlyDictionary<Service, string> accounts, long now)
    {
        if (path == null || accounts.Count == 0) return default;
        var lines = File.ReadAllLines(path);
        var count = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            if (Parse(lines[i]) is not { Legacy: true } parsed || !accounts.TryGetValue(parsed.Service, out var account)
                || string.IsNullOrWhiteSpace(account)) continue;
            lines[i] += EncodeAccount(account);
            count++;
        }
        if (count == 0) return default;

        var suffix = Guid.NewGuid().ToString("N");
        var temp = path + ".tmp-" + suffix;
        var backup = path + ".bak-" + suffix;
        try
        {
            File.WriteAllLines(temp, lines, Encoding.UTF8);
            File.Replace(temp, path, backup);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        Load(lines, now);
        return (count, backup);
    }

    private void Load(IEnumerable<string> lines, long now)
    {
        subjects.Clear();
        combined.Clear();
        legacyCounts.Clear();
        foreach (var line in lines)
            if (Parse(line) is { } parsed)
            {
                GetOrCreate(parsed.Service, parsed.Sample.Reading.Account).Rows.Add(parsed.Sample);
                if (parsed.Legacy) legacyCounts[parsed.Service] = LegacyCount(parsed.Service) + 1;
            }
        foreach (var series in subjects.Values)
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
    public double? Share(Service service, string? account = null)
    {
        if (!subjects.TryGetValue((service, account), out var series)) return null;
        return series.Short >= EnoughShort && series.Weekly >= EnoughWeekly
            ? Math.Clamp(series.Weekly / series.Short, .02, 1) : null;
    }

    /// <summary>Records a new reading unless it duplicates the previous one for this account.</summary>
    public void Add(Service service, Reading row, long now)
    {
        if (row.State != ReadingState.Ok || !ValidTime(now)) return;
        row = new Reading(Percent(row.Weekly), Time(row.WeeklyReset), Percent(row.Short), Time(row.ShortReset), State: ReadingState.Ok,
            Account: string.IsNullOrWhiteSpace(row.Account) ? null : row.Account);
        if (row.Weekly == null && row.Short == null) return;
        if (row.Weekly == null) row = row with { WeeklyReset = null };
        if (row.Short == null) row = row with { ShortReset = null };
        var series = GetOrCreate(service, row.Account);
        var i = series.Rows.Count == 0 || series.Rows[^1].At <= now ? series.Rows.Count : LowerBound(series.Rows, now + 1);
        if (i > 0 && series.Rows[i - 1].Reading is { } before && (before.Weekly, before.Short) == (row.Weekly, row.Short)
            && !NewReset(before.WeeklyReset, row.WeeklyReset) && !NewReset(before.ShortReset, row.ShortReset))
        {
            TrimShare(series, now);
            return;
        }
        var sample = new HistorySample(now, row);
        series.Rows.Insert(i, sample);
        combined.Remove(service);
        if (i == series.Rows.Count - 1)
        {
            TrimShare(series, now);
            Count(series, sample);
        }
        else Recount(series, now);
        if (path != null) Append(path, service, sample);
        Changed?.Invoke(service, row.Account);
    }

    private Series GetOrCreate(Service service, string? account)
    {
        var key = (service, account);
        if (!subjects.TryGetValue(key, out var series))
        {
            series = new Series();
            subjects[key] = series;
        }
        return series;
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
            // Encode the optional field so commas and newlines can't change the row structure.
            file.Write(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture,
                $"{(separate ? "\n" : "")}{sample.At},{service},{row.Weekly},{row.WeeklyReset},{row.Short},{row.ShortReset}{EncodeAccount(row.Account)}\n")));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // The widget works without it.
    }

    private static string EncodeAccount(string? account) => ",b64," +
        (account == null ? "" : Convert.ToBase64String(Encoding.UTF8.GetBytes(account)));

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

    private static (Service Service, bool Legacy, HistorySample Sample)? Parse(string line)
    {
        var parts = line.Split(',');
        // Original six fields, the draft with a raw account in column 3, or six fields plus b64 and the encoded account.
        if (parts.Length is < 6 or > 8) return null;
        if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var at) || !ValidTime(at)) return null;
        if (!Enum.TryParse<Service>(parts[1], out var service) || !Enum.IsDefined(service)) return null;
        var shift = parts.Length == 7 ? 1 : 0;
        var weeklyCol = 2 + shift;
        var weeklyResetCol = 3 + shift;
        var shortCol = 4 + shift;
        var shortResetCol = 5 + shift;
        if (!ReadPercent(parts[weeklyCol], out var week) || !ReadPercent(parts[shortCol], out var hours) || (week == null && hours == null)) return null;
        var account = parts.Length == 7 ? parts[2] : null;
        if (parts.Length == 8)
        {
            if (parts[6] != "b64") return null;
            try { account = Encoding.UTF8.GetString(Convert.FromBase64String(parts[7])); }
            catch (FormatException) { return null; }
        }
        if (string.IsNullOrWhiteSpace(account)) account = null;
        return (service, parts.Length == 6, new(at, new Reading(week, week == null ? null : ReadTime(parts[weeklyResetCol]),
            hours, hours == null ? null : ReadTime(parts[shortResetCol]), State: ReadingState.Ok, Account: account)));

        static bool ReadPercent(string text, out double? value)
        {
            value = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? Percent(parsed) : null;
            return value != null || text.Length == 0;
        }
        static long? ReadTime(string text) => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? Time(value) : null;
    }
}
