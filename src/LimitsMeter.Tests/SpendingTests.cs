using LimitsMeter.Core;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.Tests;

/// <summary>Made-up logs in the shape of the real ones.</summary>
public sealed class SpendingTests : IDisposable
{
    private static readonly long Now = DateTimeOffset.Parse("2026-12-24T12:00:00Z").ToUnixTimeSeconds();
    private readonly string folder = Directory.CreateTempSubdirectory("spending").FullName;
    private readonly Prices prices = new();
    private string Ledger => Path.Combine(folder, "data", "spending.csv");
    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static string Claude(string id, int output, string time = "2026-12-24T10:00:00.000Z", string more = "") => """
        {"type":"assistant","timestamp":"TIME","requestId":"rID","message":{"id":"mID","model":"claude-opus-5-6","content":[{"text":"SECRET words"}],"usage":{"input_tokens":100000,"cache_creation_input_tokens":300000,"cache_read_input_tokens":1000000,"output_tokens":OUTPUT,"cache_creation":{"ephemeral_1h_input_tokens":200000,"ephemeral_5m_input_tokens":100000}MORE}}}
        """.Trim().Replace("TIME", time).Replace("ID", id).Replace("OUTPUT", $"{output}").Replace("MORE", more) + "\n";

    private static string Codex(long input, long cached, long output, long total) => """
        {"timestamp":"2026-12-24T10:00:00Z","type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":TOTAL},"last_token_usage":{"input_tokens":INPUT,"cached_input_tokens":CACHED,"output_tokens":OUTPUT}}}}
        """.Trim().Replace("TOTAL", $"{total}").Replace("INPUT", $"{input}").Replace("CACHED", $"{cached}").Replace("OUTPUT", $"{output}") + "\n";

    private LogFolder Folder(Service service) => new(service, Directory.CreateDirectory(Path.Combine(folder, service.ToString(), "one")).Parent!.FullName);
    private double Dollars(Spending spending, Service service, long from = 0) => Math.Round(spending.Total(service, from, prices).Dollars, 6);

    [Fact]
    public void Claude_is_counted_once_and_its_deleted_logs_are_kept()
    {
        var logs = Folder(Service.Claude);
        var file = Path.Combine(logs.Path, "one", "a.jsonl");
        // An answer that grows, one more line that is still being written, and a copy of it all in a resumed session.
        File.WriteAllText(file, "{\"type\":\"user\",\"usage\":1}\nnot json \"usage\" \"assistant\"\n" + Claude("1", 1) + Claude("1", 100_000) + Claude("2", 100_000)[..^20]);
        File.WriteAllText(Path.Combine(logs.Path, "b.jsonl"), Claude("1", 100_000));
        const double one = .4 + .5 + 1.6 + .2 + 2;
        var spending = new Spending(Ledger);
        spending.Scan([logs], Now);
        Assert.Equal(one, Dollars(spending, Service.Claude));

        File.AppendAllText(file, Claude("2", 100_000)[^20..] + Claude("3", 100_000, more: ",\"speed\":\"fast\""));
        spending = new Spending(Ledger); // It goes on from the place where the last one stopped.
        spending.Scan([logs], Now);
        Assert.Equal(4 * one, Dollars(spending, Service.Claude), 6);
        Assert.Equal(0, Dollars(spending, Service.Claude, Now));

        Directory.Delete(logs.Path, recursive: true);
        spending = new Spending(Ledger);
        spending.Scan([logs], Now);
        Assert.Equal(4 * one, Dollars(spending, Service.Claude), 6);
        var kept = File.ReadAllText(Ledger);
        Assert.DoesNotContain("SECRET", kept);
        Assert.DoesNotContain(folder, kept, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Old_requests_are_put_together_without_changing_the_sum()
    {
        var logs = Folder(Service.Claude);
        var file = Path.Combine(logs.Path, "a.jsonl");
        File.WriteAllText(file, string.Concat(Enumerable.Range(0, 50).Select(i => Claude($"{i}", 1000 + i, $"2026-09-0{1 + i % 5}T10:00:00Z"))));
        var spending = new Spending(Ledger);
        spending.Scan([logs], DateTimeOffset.Parse("2026-09-06T12:00:00Z").ToUnixTimeSeconds());
        var before = spending.Total(Service.Claude, 0, prices);
        Assert.True(before.Dollars > 0);
        spending.Scan([logs], Now);
        Assert.Equal(5, File.ReadLines(Ledger).Count(line => line.StartsWith("spent")));
        File.Copy(file, Path.Combine(logs.Path, "copy.jsonl"));
        foreach (var known in new[] { spending, new Spending(Ledger) })
        {
            known.Scan([logs], Now + 86400);
            Assert.Equal((before.Tokens, Math.Round(before.Dollars, 6)), (known.Total(Service.Claude, 0, prices).Tokens, Dollars(known, Service.Claude)));
        }
    }

    [Fact]
    public void Codex_is_counted_by_its_model_and_the_size_of_the_request()
    {
        var logs = Folder(Service.Codex);
        File.WriteAllText(Path.Combine(logs.Path, "one", "a.jsonl"), "{\"type\":\"turn_context\",\"payload\":{\"model\":\"gpt-6.2-sol\"}}\n"
            + Codex(200_000, 100_000, 10_000, 200_000) + Codex(200_000, 100_000, 10_000, 200_000) // The same is written twice.
            + Codex(300_000, 100_000, 10_000, 500_000)
            + "{\"type\":\"turn_context\",\"payload\":{\"model\":\"gpt-99\"}}\n" + Codex(1000, 0, 500, 501_000));
        var spending = new Spending(null);
        spending.Scan([logs], Now);
        Assert.Equal(.2 + .01 + .1 + (.8 + .02 + .15), Dollars(spending, Service.Codex), 6);
        Assert.Equal(new Dictionary<string, long> { ["gpt-99"] = 1500 }, spending.Total(Service.Codex, 0, prices).Unpriced);
    }

    [Fact]
    public void Antigravity_is_read_from_its_database()
    {
        var logs = Folder(Service.Antigravity);
        var file = Path.Combine(logs.Path, "talk.db");
        byte[] usage = [.. Number(1, 1437), .. Number(2, 100_000), .. Number(3, 10_000), .. Number(5, 200_000), .. Number(9, 4000)];
        var at = Now - 5 * 86400;
        TestDatabase.Make(file, "create table steps(idx integer, metadata blob); create table gen_metadata(idx integer, data blob);"
            + $"insert into steps values(0, x'{Hex([.. Bytes(1, Number(1, at)), .. Bytes(9, usage)])}');"
            + $"insert into gen_metadata values(0, x'{Hex(Bytes(1, [.. Bytes(4, usage), .. Bytes(19, "gemini-4-carbon"u8.ToArray())]))}'), (1, x'ffff');");
        File.WriteAllText(Path.Combine(logs.Path, "broken.db"), "not a database");
        var spending = new Spending(null);
        spending.Scan([logs], Now);
        spending.Scan([logs], Now);
        Assert.Equal((.4 + .04 + .2, at), (Dollars(spending, Service.Antigravity), spending.First(Service.Antigravity)));

        static byte[] Varint(long value)
        {
            var bytes = new List<byte>();
            for (; value > 127; value >>= 7) bytes.Add((byte)(value & 127 | 128));
            return [.. bytes, (byte)value];
        }
        static byte[] Number(int field, long value) => [.. Varint(field << 3), .. Varint(value)];
        static byte[] Bytes(int field, byte[] value) => [.. Varint(field << 3 | 2), .. Varint(value.Length), .. value];
        static string Hex(byte[] value) => Convert.ToHexString(value);
    }

    [Fact]
    public async Task Prices_and_logs_are_read_once_a_day_by_themselves()
    {
        var (now, asked, scans) = (DateTimeOffset.Parse("2027-02-10T12:00:00Z").ToUnixTimeSeconds(), new List<Uri>(), 0);
        var online = false;
        var costs = new Costs(new Spending(null), new Prices(), () => { scans++; return []; }, address =>
        {
            asked.Add(address);
            return Task.FromResult(online && address == Prices.Pages[Service.Claude] ? File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PricePages", "claude.md")) : null);
        }, () => now);
        await costs.Refresh(looking: false);
        Assert.Equal((3, 1), (asked.Count, scans));
        await costs.Refresh(looking: false);
        Assert.Equal((3, 1), (asked.Count, scans));
        (now, online) = (now + 3700, true); // Without a network it tries again in an hour.
        await costs.Refresh(looking: true);
        Assert.Equal((6, 2), (asked.Count, scans));
        Assert.Equal(Spending.DayOf(now), costs.PricesOf(Service.Claude));
        now += 3700;
        await costs.Refresh(looking: false);
        Assert.Equal((8, 2), (asked.Count, scans)); // Only the two pages that have not been read today.
    }

    [Fact]
    public async Task A_page_with_prices_that_is_not_understood_waits_for_the_next_day()
    {
        var (now, asked) = (DateTimeOffset.Parse("2027-02-10T10:00:00Z").ToUnixTimeSeconds(), 0);
        var costs = new Costs(new Spending(null), new Prices(), () => [], _ => { asked++; return Task.FromResult<string?>("<html>It looks different now</html>"); }, () => now);
        await costs.Refresh(looking: false);
        now += 3700;
        await costs.Refresh(looking: false);
        Assert.Equal(3, asked);
        now += 86400;
        await costs.Refresh(looking: false);
        Assert.Equal(6, asked);
    }
}

internal static class TestDatabase
{
    public static void Make(string path, string commands)
    {
        Assert.Equal(0, sqlite3_open(path, out var database));
        try { Assert.Equal(0, sqlite3_exec(database, commands, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero)); }
        finally { _ = sqlite3_close(database); }
    }

    [System.Runtime.InteropServices.DllImport("winsqlite3.dll")] private static extern int sqlite3_open([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string path, out IntPtr database);
    [System.Runtime.InteropServices.DllImport("winsqlite3.dll")] private static extern int sqlite3_exec(IntPtr database, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string commands, IntPtr callback, IntPtr argument, IntPtr error);
    [System.Runtime.InteropServices.DllImport("winsqlite3.dll")] private static extern int sqlite3_close(IntPtr database);
}
