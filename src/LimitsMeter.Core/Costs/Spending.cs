using System.Globalization;
using System.Text;

namespace LimitsMeter.Core.Costs;

/// <summary>Tokens of one request, or of all alike requests of one old day.</summary>
/// <param name="Prompt">Everything that was sent, with the cache: some prices depend on it.</param>
public sealed record Spent(Service Service, long At, string Model, long Input, long Write, long WriteHour, long Read, long Output, bool Fast = false, long Count = 1, long? Whole = null)
{
    public long Prompt => Whole ?? Input + Write + WriteHour + Read;
    public long Tokens => Input + Write + WriteHour + Read + Output;
}

public readonly record struct Sum(double Dollars, long Tokens, IReadOnlyDictionary<string, long> Unpriced);

/// <summary>
/// How many tokens the programs have spent, by their own logs on this computer. Only counters, times and names of models are taken out
/// of the logs and kept, so the sums stay when a program deletes its old logs. Money is not kept: it follows from the prices.
/// </summary>
public sealed class Spending
{
    /// <summary>Older requests are put together by days. Until then every one is known by its key and is not counted twice.</summary>
    private const long Fresh = 60 * 86400;
    /// <summary>Where prices of some models change. Requests are put together only between them.</summary>
    private static readonly long[] Steps = [100_000, 200_000, 272_000, long.MaxValue];

    private readonly string? path;
    private readonly object gate = new(), reading = new();
    private readonly Dictionary<ulong, Spent> rows = [];
    private readonly Dictionary<Service, long> settled = [];
    private Dictionary<ulong, LogState> files = [];

    public Spending(string? path)
    {
        this.path = path;
        try { if (path != null && File.Exists(path)) Load(File.ReadLines(path)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public void Add(ulong key, Spent row)
    {
        if (row.Tokens <= 0) return;
        lock (gate)
        {
            if (row.At < settled.GetValueOrDefault(row.Service)) return; // Counted already in the sum of its day.
            // While an answer is being written, the log repeats it with a growing number.
            if (!rows.TryGetValue(key, out var known) || row.Output > known.Output) rows[key] = row;
        }
    }

    /// <summary>Reads what is new in the logs. Slow the first time.</summary>
    public void Scan(IEnumerable<LogFolder> folders, long now, CancellationToken stop = default)
    {
        lock (reading)
        {
            var next = new Dictionary<ulong, LogState>();
            var before = Fingerprint();
            foreach (var folder in folders) LogReader.Read(folder, files, next, Add, stop);
            var changed = next.Count != files.Count || next.Any(item => !files.TryGetValue(item.Key, out var old) || old != item.Value);
            files = next;
            if (Settle(now) | changed | before != Fingerprint()) Save();
        }
    }

    private (int, long) Fingerprint() { lock (gate) return (rows.Count, rows.Values.Sum(row => row.Tokens)); }

    public long? First(Service service)
    {
        lock (gate) return rows.Values.Where(row => row.Service == service).Select(row => (long?)row.At).Min();
    }

    /// <summary>The busiest first.</summary>
    public IReadOnlyList<string> Models(Service service)
    {
        lock (gate) return [.. rows.Values.Where(row => row.Service == service).GroupBy(row => row.Model).OrderByDescending(model => model.Sum(row => row.Tokens)).Select(model => model.Key)];
    }

    /// <summary>Every request by the price of its own day.</summary>
    public Sum Total(Service service, long from, Prices prices)
    {
        Spent[] chosen;
        lock (gate) chosen = [.. rows.Values.Where(row => row.Service == service && row.At >= from)];
        var (dollars, tokens, unpriced) = (0.0, 0L, new Dictionary<string, long>());
        var known = new Dictionary<(string, DateOnly), Price?>();
        foreach (var row in chosen)
        {
            tokens += row.Tokens;
            var key = (row.Model, DayOf(row.At));
            if (!known.TryGetValue(key, out var price)) known[key] = price = prices.Of(key.Model, key.Item2);
            if (price == null) unpriced[row.Model] = unpriced.GetValueOrDefault(row.Model) + row.Tokens;
            else dollars += Cost(row, price);
        }
        return new(dollars, tokens, unpriced);
    }

    public static double Cost(Spent row, Price price)
    {
        var rates = price.For(row.Prompt);
        // The fast mode of Claude costs twice as much, the cache too.
        return (row.Input * rates.Input + row.Write * rates.Write + row.WriteHour * rates.WriteHour + row.Read * rates.Read + row.Output * rates.Output)
            / 1e6 * (row.Fast ? 2 : 1);
    }

    public static DateOnly DayOf(long at) => DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime);

    private bool Settle(long now)
    {
        lock (gate)
        {
            var edge = new DateTimeOffset(DayOf(now - Fresh).ToDateTime(TimeOnly.MinValue)).ToUnixTimeSeconds();
            var old = rows.Where(item => item.Value.Count == 1 && item.Value.Whole == null && item.Value.At < edge).ToArray();
            foreach (var service in LimitModel.Services) settled[service] = Math.Max(settled.GetValueOrDefault(service), edge);
            if (old.Length == 0) return false;
            foreach (var (key, _) in old) rows.Remove(key);
            foreach (var group in old.Select(item => item.Value).GroupBy(row => (row.Service, Day: DayOf(row.At), row.Model, row.Fast, Step: Steps.First(step => row.Prompt <= step))))
            {
                var name = LogReader.Key($"{group.Key}");
                var all = rows.TryGetValue(name, out var before) ? group.Append(before) : group;
                rows[name] = new(group.Key.Service, all.Min(row => row.At), group.Key.Model, all.Sum(row => row.Input), all.Sum(row => row.Write), all.Sum(row => row.WriteHour),
                    all.Sum(row => row.Read), all.Sum(row => row.Output), group.Key.Fast, all.Sum(row => row.Count), all.Max(row => row.Prompt));
            }
            return true;
        }
    }

    // ------------------------------------------------------------------ file
    private void Load(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            var parts = line.Split(',');
            try
            {
                if (parts is ["log", var file, var place, var model]) files[ulong.Parse(file, NumberStyles.HexNumber)] = new(Long(place), model);
                else if (parts is ["settled", var service, var at]) settled[Enum.Parse<Service>(service)] = Long(at);
                else if (parts is ["spent", _, _, _, _, _, _, _, _, _, _, _, _, _])
                    rows[ulong.Parse(parts[1], NumberStyles.HexNumber)] = new(Enum.Parse<Service>(parts[2]), Long(parts[3]), parts[4], Long(parts[5]), Long(parts[6]), Long(parts[7]),
                        Long(parts[8]), Long(parts[9]), parts[10] == "1", Long(parts[11]), parts[12] == "" ? null : Long(parts[12]));
            }
            catch (Exception error) when (error is FormatException or OverflowException or ArgumentException) { } // One spoiled line.
        }
        static long Long(string text) => long.Parse(text, CultureInfo.InvariantCulture);
    }

    private void Save()
    {
        if (path == null) return;
        var text = new StringBuilder();
        lock (gate)
        {
            foreach (var (service, at) in settled) text.Append(CultureInfo.InvariantCulture, $"settled,{service},{at}\n");
            foreach (var (file, state) in files) text.Append(CultureInfo.InvariantCulture, $"log,{file:x},{state.Place},{state.Model}\n");
            foreach (var (key, row) in rows)
                text.Append(CultureInfo.InvariantCulture, $"spent,{key:x},{row.Service},{row.At},{row.Model},{row.Input},{row.Write},{row.WriteHour},{row.Read},{row.Output},{(row.Fast ? 1 : 0)},{row.Count},{row.Whole},\n");
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".new", text.ToString());
            File.Move(path + ".new", path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // The logs are still there for the next time.
    }
}
