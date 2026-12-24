using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LimitsMeter.Core.Costs;

/// <summary>Dollars for a million tokens.</summary>
/// <param name="Write">Into the cache for minutes.</param>
/// <param name="WriteHour">Into the cache for an hour or longer.</param>
public sealed record Rates(double Input, double Write, double WriteHour, double Read, double Output);

/// <summary>What one model costs from this day on.</summary>
/// <param name="Limit">A request with more tokens than this is paid by the rates of Long, all of it.</param>
public sealed record Price(string Model, DateOnly From, Rates Usual, long Limit = 0, Rates? Long = null)
{
    public Rates For(long prompt) => Long != null && prompt > Limit ? Long : Usual;
}

/// <summary>
/// Prices of the models with the day each one came into force: what was spent before stays counted by the old one.
/// The first list comes with the program; changes are found on the official pages and kept in a file.
/// </summary>
public sealed partial class Prices
{
    public static readonly IReadOnlyDictionary<Service, Uri> Pages = new Dictionary<Service, Uri>
    {
        [Service.Codex] = new("https://developers.openai.com/api/docs/pricing.md"),
        [Service.Claude] = new("https://platform.claude.com/docs/en/about-claude/pricing.md"),
        [Service.Antigravity] = new("https://ai.google.dev/gemini-api/docs/pricing.md.txt"),
    };
    /// <summary>A page that has become something else must not spoil the sums.</summary>
    private const int FewestModels = 3;
    private const double WildestChange = 10;

    private sealed record Kept(Dictionary<Service, DateOnly> Checked, List<Price> Prices);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private readonly string? path;
    private readonly object gate = new();
    private readonly Dictionary<Service, DateOnly> seen = [];
    private readonly List<Price> own = []; // Found by this copy of the program.
    private Dictionary<string, Price[]> byModel = [];
    private readonly List<Price> first;

    /// <param name="path">Null: nothing is read or written.</param>
    public Prices(string? path = null)
    {
        this.path = path;
        using (var list = typeof(Prices).Assembly.GetManifestResourceStream("prices.json")!)
        {
            var shipped = JsonSerializer.Deserialize<Kept>(list, Json)!;
            first = shipped.Prices;
            foreach (var (service, day) in shipped.Checked) seen[service] = day;
        }
        try
        {
            if (path != null && File.Exists(path) && JsonSerializer.Deserialize<Kept>(File.ReadAllText(path), Json) is { Checked: not null, Prices: not null } kept)
            {
                own.AddRange(kept.Prices.Where(price => price is { Model: not null, Usual: not null }));
                foreach (var (service, day) in kept.Checked) if (day > CheckedOn(service)) seen[service] = day;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { } // The next check finds them again.
        Index();
    }

    /// <summary>The last day when the page of this company was read.</summary>
    public DateOnly CheckedOn(Service service) { lock (gate) return seen.GetValueOrDefault(service); }

    /// <summary>The price in force on that day. A model that was not known yet has the first price it got.</summary>
    public Price? Of(string model, DateOnly day)
    {
        lock (gate)
            return Find(model) is { } known ? known.LastOrDefault(price => price.From <= day) ?? known[0] : null;
    }

    /// <summary>Every model of the company with its prices from the oldest known one.</summary>
    /// <param name="others">Models of other companies to add: Antigravity runs Claude too.</param>
    public IReadOnlyList<IReadOnlyList<Price>> History(Service service, IReadOnlyCollection<string>? others = null)
    {
        var name = service switch { Service.Codex => "gpt-", Service.Claude => "claude-", _ => "gemini-" };
        lock (gate) return [.. byModel.Where(model => model.Key.StartsWith(name, StringComparison.Ordinal) || others?.Contains(model.Key) == true).Select(model => model.Value)];
    }

    /// <summary>The price that has taken the place of another one since that day.</summary>
    public Price? ChangedSince(string model, DateOnly day)
    {
        lock (gate) return Find(model) is { Length: > 1 } known && known[^1].From >= day ? known[^1] : null;
    }

    /// <summary>Takes in a page. Returns the prices that are new; null when the page could not be understood.</summary>
    public IReadOnlyList<Price>? Learn(Service service, string page, DateOnly today)
    {
        var found = Parse(service, service == Service.Antigravity ? WithoutEnded(page, today) : page);
        if (found.Count < FewestModels) return null;
        lock (gate)
        {
            var news = new List<Price>();
            foreach (var price in found)
            {
                var last = byModel.GetValueOrDefault(price.Model)?[^1];
                if (last != null && (last with { From = default }) == (price with { From = default })) continue;
                if (last != null && Wild(last.Usual, price.Usual)) continue;
                news.Add(price with { From = today }); // Of() gives a new model its first price for the days before as well.
            }
            own.RemoveAll(old => news.Any(price => (price.Model, price.From) == (old.Model, old.From)));
            own.AddRange(news);
            seen[service] = today;
            Index();
            Save();
            return news;
        }

        static bool Wild(Rates before, Rates after) => new[] { (before.Input, after.Input), (before.Write, after.Write), (before.WriteHour, after.WriteHour), (before.Read, after.Read), (before.Output, after.Output) }
            .Any(pair => pair.Item2 > pair.Item1 * WildestChange || pair.Item2 < pair.Item1 / WildestChange);
    }

    private void Index() => byModel = first.Concat(own).GroupBy(price => price.Model)
        .ToDictionary(group => group.Key, group => Changes(group.GroupBy(price => price.From).Select(same => same.Last()).OrderBy(price => price.From)).ToArray());

    /// <summary>A copy of the program may have found the same price on another day than the list that comes with it.</summary>
    private static IEnumerable<Price> Changes(IEnumerable<Price> prices)
    {
        Price? last = null;
        foreach (var price in prices)
        {
            if (last == null || (last with { From = default }) != (price with { From = default })) yield return price;
            last = price;
        }
    }

    /// <summary>Logs add the effort or the day of the model to its name. Any other ending is another model.</summary>
    private Price[]? Find(string model)
    {
        var name = Ending().Replace(model, "");
        foreach (var known in new[] { model, name, name + "-preview", name.Replace("gemini-4-", "gemini-") })
            if (byModel.TryGetValue(known, out var prices)) return prices;
        return null;
    }

    private void Save()
    {
        if (path == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(new Kept(seen, own), Json));
            File.Move(path + ".new", path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // ------------------------------------------------------------------ pages
    public static IReadOnlyList<Price> Parse(Service service, string page) => (service switch
    {
        Service.Claude => Claude(page),
        Service.Codex => OpenAi(page),
        _ => Gemini(page),
    }).GroupBy(price => price.Model).Select(same => same.First()).ToList();

    /// <summary>One table: | Claude Haiku 5.5 (for prompts up to 100,000 tokens) | $0.10 / MTok | … |</summary>
    private static IEnumerable<Price> Claude(string page)
    {
        var result = new List<Price>();
        var inside = false;
        foreach (var cells in page.Split('\n').Select(Cells))
        {
            if (cells == null) { if (inside) break; continue; }
            if (cells[0] == "Model") { inside = cells.Length == 6 && cells[1].StartsWith("Base input", StringComparison.Ordinal); continue; }
            if (!inside || cells.Length != 6 || !cells[0].StartsWith("Claude ", StringComparison.Ordinal)) continue;
            var numbers = cells.Skip(1).Select(Dollars).ToArray();
            if (numbers.Any(number => number == null)) continue;
            var rates = new Rates(numbers[0]!.Value, numbers[1]!.Value, numbers[2]!.Value, numbers[3]!.Value, numbers[4]!.Value);
            var model = cells[0].Split('(')[0].Trim().ToLowerInvariant().Replace(' ', '-').Replace('.', '-');
            var over = Regex.Match(cells[0], @"prompts over ([\d,]+) tokens");
            var known = result.FindIndex(price => price.Model == model);
            if (over.Success && known >= 0)
                result[known] = result[known] with { Limit = long.Parse(over.Groups[1].Value, NumberStyles.AllowThousands, CultureInfo.InvariantCulture), Long = rates };
            else if (known < 0) result.Add(new(model, default, rates));
        }
        return result;
    }

    /// <summary>The tables of the usual speed; the columns are told by their names.</summary>
    private static IEnumerable<Price> OpenAi(string page)
    {
        var start = page.IndexOf("### Standard pricing data", StringComparison.Ordinal);
        if (start < 0) yield break;
        var end = page.IndexOf("\n### ", start + 5, StringComparison.Ordinal);
        var limit = Regex.Match(page, @"Above ([\d,]+) input tokens");
        var above = limit.Success ? long.Parse(limit.Groups[1].Value, NumberStyles.AllowThousands, CultureInfo.InvariantCulture) : 272000;
        string[]? head = null;
        foreach (var cells in page[start..(end < 0 ? page.Length : end)].Split('\n').Select(Cells))
        {
            if (cells == null) { head = null; continue; }
            if (cells[0] == "Model") { head = [.. cells.Select(cell => cell.ToLowerInvariant())]; continue; }
            if (head == null || cells.Length != head.Length || !cells[0].StartsWith("gpt-", StringComparison.Ordinal)) continue;
            if ((Row("short context ") ?? Row("")) is not { } usual) continue;
            var longer = Row("long context ");
            yield return new(cells[0].Split('(')[0].Trim(), default, usual, longer == null ? 0 : above, longer);

            Rates? Row(string kind)
            {
                if (Column("input") is not { } input || Column("output") is not { } output) return null;
                return new(input, Column("30m write") ?? input, Column("12h write") ?? input, Column("cached input") ?? input, output);
                double? Column(string name) => Array.IndexOf(head, kind + name) is >= 0 and var at ? Dollars(cells[at]) : null;
            }
        }
    }

    /// <summary>Google announces a price ahead: "$0.75 through December 31, 2026. $1.50 starting January 1, 2027."</summary>
    private static string WithoutEnded(string page, DateOnly today) => Through().Replace(page, match =>
        DateOnly.TryParseExact(match.Groups[1].Value, "MMMM d, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) && end < today ? "" : match.Value);

    /// <summary>A section for every model, the first table in it is of the usual speed. The last cell of a row is the paid one.</summary>
    private static IEnumerable<Price> Gemini(string page)
    {
        foreach (var section in Regex.Split(page, @"^## ", RegexOptions.Multiline))
        {
            var name = Regex.Match(section, @"^[^\n]*\{#(gemini-[^}]+)\}");
            var table = Regex.Match(section, "<table>.*?</table>", RegexOptions.Singleline);
            if (!name.Success || !table.Success) continue;
            var rows = Regex.Matches(table.Value, "<tr>(.*?)</tr>", RegexOptions.Singleline)
                .Select(row => Regex.Matches(row.Groups[1].Value, @"<t[hd][^>]*>(.*?)</t[hd]>", RegexOptions.Singleline).Select(cell => cell.Groups[1].Value.Trim()).ToArray())
                .Where(cells => cells.Length > 1).ToArray();
            var (input, output, read) = (Cell("Input price"), Cell("Output price"), Cell("Context caching price"));
            if (Dollars(input) is not { } usualInput || Dollars(output) is not { } usualOutput) continue;
            var usual = Make(usualInput, usualOutput, Dollars(read));
            var longer = Second(input) is { } longInput && Second(output) is { } longOutput ? Make(longInput, longOutput, Second(read)) : null;
            yield return new(name.Groups[1].Value, default, usual, longer == null ? 0 : 200000, longer);

            string Cell(string title) => rows.FirstOrDefault(cells => cells[0].StartsWith(title, StringComparison.Ordinal))?[^1] ?? "";
            static Rates Make(double input, double output, double? read) => new(input, input, input, read ?? input, output);
            // "$2.00, prompts <= 200k tokens $4.00, prompts > 200k tokens"
            static double? Second(string cell) => cell.Contains("200k", StringComparison.Ordinal) && Money().Matches(cell) is { Count: > 1 } both ? Number(both[1]) : null;
        }
    }

    private static string[]? Cells(string line)
    {
        line = line.Trim();
        return line.Length > 2 && line[0] == '|' && line[^1] == '|' ? [.. line[1..^1].Split('|').Select(cell => cell.Trim())] : null;
    }

    private static double? Dollars(string cell) => Money().Match(cell) is { Success: true } match ? Number(match) : null;
    private static double Number(Match match) => double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\$[\d.]+(?: \([^)]*\))? through ([A-Z][a-z]+ \d{1,2}, \d{4})\.")]
    private static partial Regex Through();
    [GeneratedRegex(@"\$(\d+(?:\.\d+)?)")]
    private static partial Regex Money();
    [GeneratedRegex(@"(-(none|minimal|low|medium|high|xhigh|max|thinking|\d{8}|\d{4}-\d\d-\d\d))+$")]
    private static partial Regex Ending();
}
