using LimitsMeter.Core;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.Tests;

/// <summary>PricePages has parts of the official pages as they were on 24 December 2026.</summary>
public sealed class PricesTests : IDisposable
{
    private static readonly DateOnly Today = new(2027, 2, 10);
    private readonly string folder = Directory.CreateTempSubdirectory("prices").FullName;
    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static string Page(Service service) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PricePages",
        service switch { Service.Codex => "openai.md", Service.Claude => "claude.md", _ => "gemini.md" }));

    [Fact]
    public void Official_pages_are_understood()
    {
        var claude = Prices.Parse(Service.Claude, Page(Service.Claude)).ToDictionary(price => price.Model);
        Assert.Equal(new(4, 5, 8, .2, 20), claude["claude-opus-5-6"].Usual); // Not the fast mode, which is in another table.
        Assert.Equal(new(15, 18.75, 30, 1.5, 75), claude["claude-opus-4"].Usual);
        var haiku = claude["claude-haiku-5-5"];
        Assert.Equal((new Rates(.1, .125, .2, .01, .5), 100_000L, new Rates(.5, .625, 1, .05, 2.5)), (haiku.Usual, haiku.Limit, haiku.Long));

        var codex = Prices.Parse(Service.Codex, Page(Service.Codex)).ToDictionary(price => price.Model);
        Assert.Equal(new Price("gpt-6.2-sol", default, new(2, 2.5, 5, .1, 10), 272_000, new(4, 5, 10, .2, 15)), codex["gpt-6.2-sol"]);
        Assert.Equal(new(2.5, 2.5, 2.5, .25, 15), codex["gpt-5.4"].Usual); // Its writing into the cache has no price of its own.
        Assert.Null(codex["gpt-5.2"].Long);

        var gemini = Prices.Parse(Service.Antigravity, Page(Service.Antigravity)).ToDictionary(price => price.Model);
        Assert.Equal((new Rates(4, 4, 4, .2, 20), null), (gemini["gemini-4-carbon"].Usual, gemini["gemini-4-carbon"].Long));
        Assert.Equal((new Rates(2, 2, 2, .2, 12), 200_000L, new Rates(4, 4, 4, .4, 18)),
            (gemini["gemini-3.1-pro-preview"].Usual, gemini["gemini-3.1-pro-preview"].Limit, gemini["gemini-3.1-pro-preview"].Long));
        Assert.Equal(.75, gemini["gemini-3.8-flash"].Usual.Input); // The price of today, though the next one is announced.
    }

    [Fact]
    public void Names_in_logs_find_their_model_and_no_other()
    {
        var prices = new Prices();
        foreach (var (name, model) in new[] { ("claude-opus-5-5-medium", "claude-opus-5-5"), ("claude-haiku-4-5-20251001", "claude-haiku-4-5"),
            ("gemini-4-helium", "gemini-helium"), ("gemini-4-carbon-high", "gemini-4-carbon"), ("gpt-6.2-sol", "gpt-6.2-sol") })
            Assert.Equal(model, prices.Of(name, Today)?.Model);
        foreach (var name in new[] { "claude-opus-5-9", "gpt-6.2-sol-mini", "?", "" }) Assert.Null(prices.Of(name, Today));
    }

    [Fact]
    public void A_new_price_does_not_change_what_was_spent_before()
    {
        var file = Path.Combine(folder, "prices.json");
        var prices = new Prices(file);
        Assert.Empty(prices.Learn(Service.Claude, Page(Service.Claude), Today)!); // The list in the program is the same.
        var page = Page(Service.Claude).Replace("| Claude Opus 5.6 | $4 / MTok | $5 / MTok | $8 / MTok | $0.20 / MTok<sup>2</sup> | $20 / MTok |",
            "| Claude Opus 5.6 | $3 / MTok | $3.75 / MTok | $6 / MTok | $0.15 / MTok | $15 / MTok |\n| Claude Opus 6 | $6 / MTok | $7 / MTok | $12 / MTok | $0.30 / MTok | $30 / MTok |");
        Assert.Equal(["claude-opus-5-6", "claude-opus-6"], prices.Learn(Service.Claude, page, Today)!.Select(price => price.Model));

        var spending = new Spending(null);
        foreach (var (key, day) in new[] { (1ul, Today.AddDays(-1)), (2ul, Today) })
            spending.Add(key, new(Service.Claude, new DateTimeOffset(day.ToDateTime(new(12, 0))).ToUnixTimeSeconds(), "claude-opus-5-6", 0, 0, 0, 0, 1_000_000));
        Assert.Equal(Today, prices.ChangedSince("claude-opus-5-6", Today.AddDays(-30))?.From);
        Assert.Null(prices.ChangedSince("claude-opus-5-6", Today.AddDays(1)));
        Assert.Null(prices.ChangedSince("claude-opus-6", Today.AddDays(-30))); // New, not changed.
        foreach (var known in new[] { prices, new Prices(file) }) // Also after a restart.
        {
            Assert.Equal(35, spending.Total(Service.Claude, 0, known).Dollars, 6);
            Assert.Equal(Today, known.CheckedOn(Service.Claude));
            Assert.Equal(6, known.Of("claude-opus-6", Today.AddDays(-30))!.Usual.Input); // A new model: its first price also for the days before.
        }
    }

    [Fact]
    public void An_announced_price_comes_into_force_on_its_day()
    {
        foreach (var (day, input) in new[] { (new DateOnly(2026, 12, 31), .75), (new DateOnly(2027, 1, 1), 1.5) })
        {
            var prices = new Prices();
            Assert.NotNull(prices.Learn(Service.Antigravity, Page(Service.Antigravity), day));
            Assert.Equal((input, input * 5, input / 10), (prices.Of("gemini-3.8-flash", day)!.Usual.Input, prices.Of("gemini-3.8-flash", day)!.Usual.Output, Math.Round(prices.Of("gemini-3.8-flash", day)!.Usual.Read, 6)));
            Assert.Equal(.75, prices.Of("gemini-3.8-flash", new(2026, 12, 30))!.Usual.Input);
        }
    }

    [Fact]
    public void The_shipped_list_has_a_dated_history()
    {
        var prices = new Prices();
        foreach (var service in LimitModel.Services)
        {
            var models = prices.History(service);
            Assert.True(models.Count > 10);
            foreach (var steps in models)
            {
                Assert.NotEqual(default, steps[0].From);
                Assert.Equal(steps.Select(step => step.From).Distinct().Order(), steps.Select(step => step.From));
                Assert.All(steps.Zip(steps.Skip(1)), pair => Assert.NotEqual(pair.First with { From = default }, pair.Second with { From = default }));
            }
        }
        Assert.Contains(prices.History(Service.Antigravity, ["claude-opus-5-5"]), model => model[0].Model == "claude-opus-5-5");
        Assert.Equal([30, 20, 30], prices.History(Service.Codex).Single(model => model[0].Model == "gpt-5.6-sol").Select(step => step.Usual.Output));
        Assert.Equal(20, prices.Of("gpt-5.6-sol", new(2026, 11, 1))!.Usual.Output);
        Assert.Equal(30, prices.Of("gpt-5.6-sol", new(2020, 1, 1))!.Usual.Output); // Before the first known day: the first known price.
    }

    [Fact]
    public void The_same_price_found_on_another_day_is_no_change()
    {
        var file = Path.Combine(folder, "prices.json");
        var known = new Prices().Of("claude-opus-5-6", Today)!;
        File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(new { Checked = new Dictionary<string, DateOnly>(), Prices = new[] { known with { From = Today } } }));
        Assert.Null(new Prices(file).ChangedSince("claude-opus-5-6", Today.AddDays(-30)));
    }

    [Fact]
    public void A_strange_page_changes_nothing()
    {
        var prices = new Prices();
        var day = prices.CheckedOn(Service.Claude);
        Assert.Null(prices.Learn(Service.Claude, "<html>Sign in</html>", Today));
        Assert.Equal(day, prices.CheckedOn(Service.Claude));
        Assert.Empty(prices.Learn(Service.Claude, Page(Service.Claude).Replace("| $20 / MTok |", "| $2000 / MTok |"), Today)!);
        Assert.Equal(20, prices.Of("claude-opus-5-6", Today)!.Usual.Output);
    }

    /// <summary>With PRICE_PAGES, a folder with the whole pages, writes the list that comes with the program.</summary>
    [Fact]
    public void Writes_the_shipped_list()
    {
        if (Environment.GetEnvironmentVariable("PRICE_PAGES") is not { Length: > 0 } pages) return;
        var file = Path.Combine(pages, "prices.json");
        var prices = new Prices(file);
        foreach (var (service, name) in new[] { (Service.Codex, "openai.md"), (Service.Claude, "claude.md"), (Service.Antigravity, "gemini.md") })
            Assert.NotNull(prices.Learn(service, File.ReadAllText(Path.Combine(pages, name)), DateOnly.FromDateTime(DateTime.Now)));
    }
}
