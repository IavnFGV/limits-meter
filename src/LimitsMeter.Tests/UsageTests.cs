using System.Text.Json;
using LimitsMeter.Core;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.Tests;

public sealed class UsageTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 17, 19, 0, 0, DateTimeKind.Local);
    private static readonly string[] Names = ["PATH", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "FAKE_MODE", "FAKE_CALLS", "CODEX_HOME", "CLAUDE_CONFIG_DIR", "ANTHROPIC_API_KEY"];
    private readonly string work = Directory.CreateTempSubdirectory("limits meter ").FullName;
    private readonly string?[] before = [.. Names.Select(Environment.GetEnvironmentVariable)];

    public void Dispose()
    {
        for (var i = 0; i < Names.Length; i++) Environment.SetEnvironmentVariable(Names[i], before[i]);
        Directory.Delete(work, recursive: true);
    }

    private static long Seconds(string text) => new DateTimeOffset(DateTime.Parse(text)).ToUnixTimeSeconds();

    [Theory]
    [InlineData("Dec 17, 9:50pm", "2026-12-17T21:50:00")]
    [InlineData("Dec 22, 9pm", "2026-12-22T21:00:00")]
    [InlineData("Jan 2 at 9am", "2027-01-02T09:00:00")]
    [InlineData("1:30am", "2026-12-18T01:30:00")]
    public void Reads_reset_times(string text, string expected) => Assert.Equal(Seconds(expected), Usage.ResetTime(text, Now));

    [Fact]
    public void Reads_the_answer_of_claude()
    {
        var row = Usage.FromClaude("Plan\n\nCurrent session: 18% used · 2h of 5h · resets Dec 17, 9:50pm (Europe/Kyiv)\n" +
            "Current week (all models): 50.5% used · resets Dec 22, 9pm (Europe/Kyiv)\nCurrent week (Opus): 99% used", Now);
        Assert.Equal(new Reading(49.5, Seconds("2026-12-22T21:00:00"), 82, Seconds("2026-12-17T21:50:00"), row.Observed, ReadingState.Ok), row);
        Assert.Equal(ReadingState.Error, Usage.FromClaude("Nothing about limits", Now).State);
        Assert.Null(Usage.ResetTime("soon", Now));
    }

    [Fact]
    public void Codex_windows_are_told_by_their_length()
    {
        var row = Usage.FromCodex(JsonDocument.Parse("""{"primary":{"usedPercent":45,"windowDurationMins":10080,"resetsAt":1798059660},"secondary":null}""").RootElement);
        Assert.Equal((55, 1798059660, null, ReadingState.Ok), (row.Weekly, row.WeeklyReset, row.Short, row.State));
    }

    [Theory]
    [InlineData("""{"hasCredits":true,"unlimited":false,"balance":"134.1147520000"}""", 134.114752)]
    [InlineData("""{"hasCredits":false,"unlimited":false,"balance":"0"}""", null)]
    [InlineData("""{"hasCredits":true,"unlimited":true,"balance":"5"}""", null)]
    [InlineData("null", null)]
    public void Codex_tells_its_credits(string credits, double? expected) =>
        Assert.Equal(expected, Usage.FromCodex(JsonDocument.Parse("""{"primary":{"usedPercent":45,"windowDurationMins":10080},"credits":""" + credits + "}").RootElement).Credits);

    [Fact]
    public async Task Asks_every_program_and_stops_one_that_spends()
    {
        var bin = Directory.CreateDirectory(Path.Combine(work, "bin")).FullName;
        foreach (var name in new[] { "codex", "claude", "agy" }) // Scripts, as npm makes them.
            File.WriteAllText(Path.Combine(bin, name + ".cmd"), $"@\"{Path.Combine(AppContext.BaseDirectory, "FakeCli.exe")}\" %*\r\n");
        var calls = Path.Combine(work, "calls.txt");
        Environment.SetEnvironmentVariable("FAKE_CALLS", calls);
        Environment.SetEnvironmentVariable("USERPROFILE", work);
        Environment.SetEnvironmentVariable("APPDATA", work);
        Environment.SetEnvironmentVariable("LOCALAPPDATA", work);
        Environment.SetEnvironmentVariable("PATH", bin);
        foreach (var name in new[] { "CODEX_HOME", "CLAUDE_CONFIG_DIR" }) Environment.SetEnvironmentVariable(name, null);
        var usage = new Usage(Path.Combine(work, "data"), new SignIns(work, Environment.GetEnvironmentVariable));

        var rows = await Read("good");
        Assert.Equal((55, 1798059660, 0, 1797534079, ReadingState.Ok, "codex@example.com"), Fields(rows[Service.Codex]));
        Assert.Equal((80, null, 90, null, ReadingState.Ok, "claude@example.com"), Fields(rows[Service.Claude]));
        Assert.Equal((15.8, new DateTimeOffset(2026, 12, 25, 19, 13, 14, TimeSpan.Zero).ToUnixTimeSeconds(), 100, null, ReadingState.Ok, null), Fields(rows[Service.Antigravity]));
        Assert.Equal((50, null), (rows[Service.Antigravity].Other!.Weekly, rows[Service.Antigravity].Other!.Short));
        // Every flag that keeps the question free has arrived.
        Assert.Equal(Usage.ClaudeArguments.Replace("\"\"", ""), File.ReadAllLines(calls)[0]);
        var quotaCalls = File.ReadAllLines(calls).Length;
        var accounts = await usage.ReadAccounts();
        Assert.Equal("codex@example.com", accounts[Service.Codex]);
        Assert.Equal("claude@example.com", accounts[Service.Claude]);
        Assert.Equal(quotaCalls, File.ReadAllLines(calls).Length);

        Assert.Equal("antigravity@example.com", (await usage.ReadNamed(Service.Antigravity)).Account); // Only to be shown.
        // Another account is asked in its own folder, and a key in the environment does not get in the way.
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", "somebody else");
        foreach (var service in LimitModel.Services)
        {
            var account = Account.New(service, "Работа");
            var row = await usage.Read(service, home: account.HomeIn(work));
            Assert.Equal((ReadingState.Ok, $"{account.Id}@example.com"), (row.State, row.Account));
            Assert.True(account.HomeIn(work)!.Delete());
            Assert.False(Directory.Exists(account.HomeIn(work)!.Folder));
        }

        Assert.Equal("codex@example.com", (await Read("limits-first"))[Service.Codex].Account);
        foreach (var mode in new[] { "unknown-account", "bad-account" })
            Assert.All((await Read(mode)).Values, row => { Assert.Equal(ReadingState.Ok, row.State); Assert.Null(row.Account); });
        Assert.Equal((55, 1798059660, 0, 1797534079, ReadingState.Ok, null), Fields((await Read("no-account-reply"))[Service.Codex]));

        rows = await Read("login");
        Assert.All(rows.Values, row => Assert.Equal(ReadingState.SignIn, row.State));

        Assert.Equal(ReadingState.Old, (await Read("old"))[Service.Antigravity].State);
        rows = await Read("spends");
        Assert.Equal((ReadingState.Old, ReadingState.Old), (rows[Service.Claude].State, rows[Service.Antigravity].State));
        var asked = File.ReadAllLines(calls).Length;
        Assert.Equal(ReadingState.Old, (await Read("spends"))[Service.Claude].State);
        Assert.Equal(asked, File.ReadAllLines(calls).Length); // Not asked again, so nothing more is spent.

        Environment.SetEnvironmentVariable("PATH", Path.Combine(work, "nothing here"));
        Assert.All((await Read("good")).Values, row => Assert.Equal(ReadingState.Missing, row.State));
        // Fresh installations are found although PATH does not know them yet.
        foreach (var (service, file) in new[] { (Service.Codex, @"Programs\OpenAI\Codex\bin\codex.exe"), (Service.Claude, @".local\bin\claude.exe"), (Service.Antigravity, @"agy\bin\agy.exe") })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(work, file))!);
            File.WriteAllText(Path.Combine(work, file), "");
            Assert.Equal(Path.Combine(work, file), Cli.Find(service));
        }

        async Task<Dictionary<Service, Reading>> Read(string mode)
        {
            Environment.SetEnvironmentVariable("FAKE_MODE", mode);
            return await usage.ReadAll(LimitModel.Services);
        }
        static (double?, long?, double?, long?, ReadingState, string?) Fields(Reading row) => (row.Weekly, row.WeeklyReset, row.Short, row.ShortReset, row.State, row.Account);
    }

    /// <summary>A launcher had chosen another account, and its limits were shown under the name of the main one.</summary>
    [Fact]
    public async Task The_choice_of_a_launcher_does_not_change_the_main_account()
    {
        var bin = Directory.CreateDirectory(Path.Combine(work, "bin")).FullName;
        File.WriteAllText(Path.Combine(bin, "claude.cmd"), $"@\"{Path.Combine(AppContext.BaseDirectory, "FakeCli.exe")}\" %*\r\n");
        Environment.SetEnvironmentVariable("PATH", bin);
        Environment.SetEnvironmentVariable("FAKE_MODE", "good");
        Environment.SetEnvironmentVariable("FAKE_CALLS", Path.Combine(work, "calls.txt"));
        var usage = new Usage(Path.Combine(work, "data"), new SignIns(work, Environment.GetEnvironmentVariable));

        Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", Path.Combine(work, ".claude-accounts", "second"));
        Assert.Equal("claude@example.com", (await usage.Read(Service.Claude)).Account);
        Assert.Equal("claude@example.com", (await usage.ReadAccounts())[Service.Claude]);
        var added = Account.New(Service.Claude, "Работа");
        Assert.Equal($"{added.Id}@example.com", (await usage.Read(Service.Claude, home: added.HomeIn(work))).Account);
        // Whoever has moved the only sign-in elsewhere is still asked there.
        Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", Path.Combine(work, "moved"));
        Assert.Equal("moved@example.com", (await usage.Read(Service.Claude)).Account);
    }

    /// <summary>Every start of the real program reads hundreds of megabytes.</summary>
    [Fact]
    public async Task Who_is_signed_in_to_Claude_is_asked_again_only_after_a_change()
    {
        var bin = Directory.CreateDirectory(Path.Combine(work, "bin")).FullName;
        File.WriteAllText(Path.Combine(bin, "claude.cmd"), $"@\"{Path.Combine(AppContext.BaseDirectory, "FakeCli.exe")}\" %*\r\n");
        Environment.SetEnvironmentVariable("PATH", bin);
        Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", null);
        Environment.SetEnvironmentVariable("FAKE_CALLS", Path.Combine(work, "calls.txt"));
        var usage = new Usage(Path.Combine(work, "data"), new SignIns(work, Environment.GetEnvironmentVariable));
        var keys = Path.Combine(Directory.CreateDirectory(Path.Combine(work, ".claude")).FullName, ".credentials.json");

        Assert.Equal("claude@example.com", await Read("good"));
        Assert.Null(await Read("unknown-account")); // Without the file there is nothing to see a change by.
        File.WriteAllText(keys, "a");
        Assert.Equal("claude@example.com", await Read("good"));
        Assert.Equal("claude@example.com", await Read("unknown-account")); // Not asked.
        File.WriteAllText(keys, "another");
        Assert.Null(await Read("unknown-account"));
        Assert.Equal("claude@example.com", await Read("good")); // An answer without a name is not kept.

        var home = Account.New(Service.Claude, "Работа").HomeIn(work)!;
        Directory.CreateDirectory(home.Folder);
        File.WriteAllText(Path.Combine(home.Folder, ".credentials.json"), "a");
        Assert.NotNull(await Read("good", home));
        Assert.NotNull(await Read("unknown-account", home));
        usage.Forget(home);
        Assert.Null(await Read("unknown-account", home));

        async Task<string?> Read(string mode, Home? home = null)
        {
            Environment.SetEnvironmentVariable("FAKE_MODE", mode);
            var row = await usage.Read(Service.Claude, home: home);
            Assert.Equal(ReadingState.Ok, row.State);
            return row.Account;
        }
    }

    [Fact]
    public void Activity_is_the_newest_session_file()
    {
        var folder = Directory.CreateDirectory(Path.Combine(work, "a", "b")).FullName;
        Assert.Null(Activity.Age(work, DateTime.UtcNow));
        var time = DateTime.UtcNow;
        foreach (var (name, age) in new[] { ("1.jsonl", 500), ("2.jsonl", 40), ("3.txt", 1) })
        {
            File.WriteAllText(Path.Combine(folder, name), "");
            File.SetLastWriteTimeUtc(Path.Combine(folder, name), time.AddSeconds(-age));
        }
        Assert.Equal(40, Activity.Age(work, time));
        Assert.Equal(1, Activity.Age(work, time, "*.txt"));
        Assert.Null(Activity.Age(Path.Combine(work, "none"), time));
    }
}
