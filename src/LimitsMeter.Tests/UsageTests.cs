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

    /// <summary>The old way of asking printed whole percents and whole minutes. A row begun with it has to go on with the new one.</summary>
    [Fact]
    public void The_history_of_claude_goes_on_after_the_new_way_of_asking()
    {
        var reset = DateTimeOffset.FromUnixTimeSeconds(Seconds("2026-12-17T21:50:00"));
        var week = DateTimeOffset.FromUnixTimeSeconds(Seconds("2026-12-22T21:00:00"));
        var before = Usage.FromClaude("Current session: 69% used · resets Dec 17, 9:50pm (X)\nCurrent week (all models): 12% used · resets Dec 22, 9pm (X)", Now) with { Account = "a@example.com" };
        var after = New(69, 68.3, reset.AddSeconds(-.4));
        Assert.Equal(before with { Observed = null }, after with { Observed = null });

        var (path, old) = (Path.Combine(work, "history.csv"), Path.Combine(work, "old.csv"));
        var at = Seconds("2026-12-17T19:00:00");
        new History(path, at).Add(Service.Claude, before, at);
        var line = File.ReadAllText(path);
        var history = new History(path, at + 60);
        history.Add(Service.Claude, after, at + 60);
        history.Add(Service.Claude, New(69, 68.9, reset.AddSeconds(.7)), at + 120);
        Assert.Equal(line, File.ReadAllText(path)); // The same numbers are not a new record.
        history.Add(Service.Claude, New(70, 69.1, reset.AddSeconds(.2)), at + 180);
        Assert.Equal(["a@example.com"], history.Accounts(Service.Claude));
        Assert.Equal([31, 30], history.AllSamples(Service.Claude).Select(row => row.Reading.Short!.Value));

        // And the file is the same, letter by letter, as the old way would have made it.
        var usual = new History(old, at);
        usual.Add(Service.Claude, before, at);
        usual.Add(Service.Claude, before with { Short = 30 }, at + 180);
        Assert.Equal(File.ReadAllText(old), File.ReadAllText(path));

        Reading New(int used, double precise, DateTimeOffset end) => Usage.FromClaude(JsonSerializer.SerializeToElement(new
        {
            five_hour = new { utilization = used, utilization_precise = precise, resets_at = end.ToString("O") },
            seven_day = new { utilization = 12, utilization_precise = 11.3, resets_at = week.ToString("O") },
        })) with { Account = "a@example.com" };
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
        Assert.Equal(ReadingState.Ok, (await Read("no-log-flag"))[Service.Antigravity].State); // A version that cannot do without its log.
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

    /// <summary>/usage reads all sessions of a week each time, so it is only for a version that does not know the cheap question.</summary>
    [Theory]
    [InlineData("no-question")]
    [InlineData("closes")]
    [InlineData("mute")]
    [InlineData("heavy")]
    public async Task An_old_Claude_is_asked_the_expensive_question_once_in_half_an_hour(string mode)
    {
        var calls = FakeClaude(mode);
        var clock = TimeSpan.Zero;
        var usage = new Usage(Path.Combine(work, "data"), new SignIns(work, Environment.GetEnvironmentVariable)) { Clock = () => clock, ClaudeWait = TimeSpan.FromSeconds(mode == "mute" ? 2 : 20) };
        // The very first answer of a heavy version has already read everything.
        var first = mode == "heavy" ? 0 : 1;

        var row = await usage.Read(Service.Claude);
        Assert.Equal((80, 90, ReadingState.Ok, "claude@example.com"), (row.Weekly, row.Short, row.State, row.Account));
        Assert.Equal(first, Expensive());
        clock += TimeSpan.FromMinutes(29);
        Assert.Equal(row, await usage.Read(Service.Claude)); // With the time of the first answer.
        Assert.Equal(first, Expensive());
        var home = Account.New(Service.Claude, "Работа").HomeIn(work)!;
        Assert.Equal(ReadingState.Ok, (await usage.Read(Service.Claude, home: home)).State); // Another account waits for itself.
        Assert.Equal(first + 1, Expensive());
        clock += TimeSpan.FromMinutes(2);
        Assert.Equal(ReadingState.Ok, (await usage.Read(Service.Claude)).State);
        Assert.Equal(first + 2, Expensive());
        Environment.SetEnvironmentVariable("FAKE_MODE", "login");
        Assert.Equal(ReadingState.SignIn, (await usage.Read(Service.Claude)).State);
        Assert.Equal(first + 2, Expensive());

        int Expensive() => File.ReadAllLines(calls).Count(line => line.StartsWith("-p /usage"));
    }

    [Fact]
    public async Task Claude_gets_two_free_questions_and_nothing_else()
    {
        var calls = FakeClaude("good");
        var usage = new Usage(Path.Combine(work, "data"), new SignIns(work, Environment.GetEnvironmentVariable));
        Assert.Equal(ReadingState.Ok, (await usage.Read(Service.Claude)).State);
        var lines = File.ReadAllLines(calls);
        Assert.Equal(3, lines.Length); // The program was started once.
        Assert.All(lines[1..], line => Assert.StartsWith("""{"type":"control_request",""", line));
        Assert.Contains("\"skip_behaviors\":true", lines[2]);

        // A key instead of a plan: signed in, but there are no limits. The expensive question would not know them either.
        Environment.SetEnvironmentVariable("FAKE_MODE", "no-limits");
        Assert.Equal(ReadingState.Error, (await usage.Read(Service.Claude)).State);
        Assert.DoesNotContain(File.ReadAllLines(calls), line => line.StartsWith("-p /usage"));

        Environment.SetEnvironmentVariable("FAKE_MODE", "hang");
        using var stop = new CancellationTokenSource(1000);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => usage.Read(Service.Claude, stop.Token));
    }

    private void Fake(string program)
    {
        var bin = Directory.CreateDirectory(Path.Combine(work, "bin")).FullName;
        File.WriteAllText(Path.Combine(bin, program + ".cmd"), $"@\"{Path.Combine(AppContext.BaseDirectory, "FakeCli.exe")}\" %*\r\n");
        Environment.SetEnvironmentVariable("PATH", bin);
        Environment.SetEnvironmentVariable("CODEX_HOME", null);
        Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", null);
    }

    private string FakeClaude(string mode)
    {
        Fake("claude");
        var calls = Path.Combine(work, "calls.txt");
        Environment.SetEnvironmentVariable("FAKE_CALLS", calls);
        Environment.SetEnvironmentVariable("FAKE_MODE", mode);
        return calls;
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
