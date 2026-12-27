using System.Diagnostics;
using System.Text.Json;
using LimitsMeter.Core;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.Tests;

/// <summary>How many programs are really started, whom they are started for, what they cost, and that none is left.</summary>
public sealed class ProgramsTests : IDisposable
{
    private static readonly string[] Names = ["PATH", "FAKE_MODE", "FAKE_CALLS", "FAKE_STARTS", "CODEX_HOME", "CLAUDE_CONFIG_DIR", "USERPROFILE", "APPDATA", "LOCALAPPDATA"];
    private readonly string?[] before = [.. Names.Select(Environment.GetEnvironmentVariable)];
    private readonly string work = Directory.CreateTempSubdirectory("limits meter ").FullName;
    private readonly Usage usage;
    private readonly Expense expense = new(null);
    private readonly SignIns signIns;
    private string Data => Path.Combine(work, "data");
    private string Starts => Path.Combine(work, "starts");

    public ProgramsTests()
    {
        var bin = Directory.CreateDirectory(Path.Combine(work, "bin")).FullName;
        foreach (var name in new[] { "codex", "claude", "agy" }) File.WriteAllText(Path.Combine(bin, name + ".cmd"), $"@\"{Path.Combine(AppContext.BaseDirectory, "FakeCli.exe")}\" %*\r\n");
        foreach (var name in Names) Environment.SetEnvironmentVariable(name, null);
        foreach (var name in new[] { "USERPROFILE", "APPDATA", "LOCALAPPDATA" }) Environment.SetEnvironmentVariable(name, work);
        Environment.SetEnvironmentVariable("PATH", bin);
        Environment.SetEnvironmentVariable("FAKE_STARTS", Directory.CreateDirectory(Starts).FullName);
        Write("a", ".claude", ".credentials.json");
        Write("a", ".codex", "auth.json");
        signIns = new SignIns(work, Environment.GetEnvironmentVariable);
        usage = new Usage(Data, signIns, board: new Board(Path.Combine(work, "limits.json")), expense: expense);
    }

    public void Dispose()
    {
        usage.Dispose();
        for (var i = 0; i < Names.Length; i++) Environment.SetEnvironmentVariable(Names[i], before[i]);
        foreach (var link in new DirectoryInfo(work).GetDirectories("projects", SearchOption.AllDirectories).Where(folder => folder.LinkTarget != null)) link.Delete(); // Only the link.
        // The folder is still held for a moment by the programs that have just been stopped.
        for (var i = 0; ; i++)
            try { Directory.Delete(work, recursive: true); return; }
            catch (IOException) when (i < 50) { Thread.Sleep(100); }
    }

    /// <summary>A clock that runs, and real starts of programs: eight hours of work in Codex and Claude, then a night.</summary>
    [Fact]
    public void A_working_day_and_a_night()
    {
        long now = 1_700_000_000; // The resets of the stand-in are far ahead.
        var ages = new Dictionary<(Service, string), long>();
        var accounts = new[] { new Account(Service.Codex, OnCard: true), new Account(Service.Claude, OnCard: true), new Account(Service.Claude, "00000001", "а") };
        var meter = new Meter(false, () => now, services => Task.FromResult(services.ToDictionary(service => service, service => usage.Read(service).GetAwaiter().GetResult() with { Observed = now })), () => throw new InvalidOperationException(),
            null, account => Task.FromResult(usage.Read(account.Service, home: account.HomeIn(Data)).GetAwaiter().GetResult() with { Observed = now }),
            _ => Task.FromResult(new Sight(ages, new Dictionary<(Service, string), Reading>())));
        meter.Use(accounts);
        meter.Show([Service.Codex, Service.Claude]);
        Pass(1);
        Assert.Equal((1, 2), (Count("codex"), Count("claude")));
        ages[(Service.Codex, "")] = ages[(Service.Claude, "")] = 5;
        Pass(8);
        Assert.InRange(Count("claude"), 2 + 94, 2 + 98);
        Assert.InRange(Count("codex"), 2, 4);
        ages.Clear();
        Pass(4);
        var (codex, claude) = (Count("codex"), Count("claude"));
        Pass(12);
        Assert.Equal((codex, claude), (Count("codex"), Count("claude")));
        Assert.Equal((codex, claude), (expense.Today().Questions[Service.Codex], expense.Today().Questions[Service.Claude]));
        // The price of all of them, though they have ended.
        var programs = expense.Today().Programs;
        Assert.True(programs is { Processor: > 1, MostMemory: > 1 << 20, Memory: 0 }, programs.ToString());
        Assert.Equal(codex * 276 * 1024 + claude * 28 * 1024, programs.Traffic);
        Assert.All(Directory.GetFiles(Starts), file => Assert.EndsWith(" 1", file)); // Without the statistics of claude.

        void Pass(int hours)
        {
            for (var end = now + hours * 3600; now < end; now += 10) meter.Tick();
        }
        int Count(string name) => Directory.GetFiles(Starts, $"* {name} *").Length;
    }

    [Fact]
    public async Task Codex_tells_its_limits_in_its_own_log()
    {
        var log = Path.Combine("sessions", "2026", "12", "27", "rollout.jsonl");
        Record(-20, 30, 10);
        Assert.Null(usage.Ready(Service.Codex, null)); // Whose log it is, is not known yet.
        await usage.Read(Service.Codex);
        File.SetLastWriteTimeUtc(Path.Combine(work, ".codex", "auth.json"), DateTime.UtcNow.AddMinutes(-5));
        Assert.Null(usage.Ready(Service.Codex, null)); // Perhaps somebody else has signed in.
        await usage.Read(Service.Codex);
        var row = usage.Ready(Service.Codex, null)!;
        Assert.Equal((70, 90, 1798283067, 134.1, "codex@example.com", false), (row.Short, row.Weekly, row.ShortReset, row.Credits, row.Account, row.Shared));

        Append("{\"timestamp\":\"x\",\"type\":\"event_msg\",\"payload\":{\"type\":\"agent_message\",\"message\":\"\\\"token_count\\\" \\\"rate_limits\\\"\"}}\n");
        Record(-10, 99, 99, "codex_other"); // A limit of one model.
        Assert.Equal(70, usage.Ready(Service.Codex, null)!.Short);
        Append(Line(-5, 31, 10)); // Its end is still being written.
        Assert.Equal(70, usage.Ready(Service.Codex, null)!.Short);
        Append("\n" + new string(' ', 5000) + "\n");
        Assert.Equal(69, usage.Ready(Service.Codex, null)!.Short);
        Record(-60, 50, 50); // An older one of a branched session.
        Assert.Equal(69, usage.Ready(Service.Codex, null)!.Short);
        Write("another", ".codex", "auth.json");
        Assert.Null(usage.Ready(Service.Codex, null));

        void Append(string text) => File.AppendAllText(Path.Combine(work, ".codex", log), text);
        void Record(int ago, int hours, int week, string id = "codex")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(work, ".codex", log))!);
            Append(Line(ago, hours, week, id) + "\n");
        }
        static string Line(int ago, int hours, int week, string id = "codex") => JsonSerializer.Serialize(new
        {
            timestamp = DateTime.UtcNow.AddSeconds(ago).ToString("O"), type = "event_msg",
            payload = new
            {
                type = "token_count", info = (object?)null,
                rate_limits = new { limit_id = id, primary = new { used_percent = (double)hours, window_minutes = 300, resets_at = 1798283067 }, secondary = new { used_percent = (double)week, window_minutes = 10080, resets_at = 1798846914 }, credits = new { has_credits = true, unlimited = false, balance = "134.1" } },
            },
        });
    }

    /// <summary>Several sign-ins write into one folder; the list of what was entered tells who leads the session.</summary>
    [Fact]
    public void Only_the_account_that_works_is_found()
    {
        var one = Path.Combine(work, ".claude-accounts", "one");
        var (main, added) = (new Account(Service.Claude, OnCard: true, Email: "main@example.com"), new Account(Service.Claude, "00000001", "а", Email: "ONE@example.com"));
        Write(Email("main@example.com"), ".claude.json");
        Write(Email("one@example.com"), ".claude-accounts", "one", ".claude.json");
        Write("a", ".claude-accounts", "one", ".credentials.json");
        Directory.CreateDirectory(Path.Combine(work, ".claude", "projects", "p"));
        using (var link = Process.Start(new ProcessStartInfo("cmd", $"/c mklink /J \"{Path.Combine(one, "projects")}\" \"{Path.Combine(work, ".claude", "projects")}\"") { CreateNoWindow = true })!) link.WaitForExit();
        var watcher = new Watcher(Data, signIns, usage, () => []);
        Assert.Equal("", Working());

        Write("{}", ".claude", "projects", "p", "s1.jsonl");
        Assert.Equal("main", Working()); // Nobody has left a trace: the usual one.
        Entered(one, "s1", 1000);
        Assert.Equal("added", Working());
        Entered(Path.Combine(work, ".claude"), "s1", 2000); // Continued under another account.
        Assert.Equal("main", Working());
        Write("{}", ".claude", "projects", "p", "s2", "subagents", "agent.jsonl");
        Entered(one, "s2", 3000);
        Assert.Equal("main added", Working());
        foreach (var file in Directory.GetFiles(Path.Combine(work, ".claude", "projects"), "*.jsonl", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-10));
        Assert.Equal("", Working());

        string Working() => watcher.Look([main, added]).Ages is var ages ? string.Join(" ", new[] { ages.ContainsKey((Service.Claude, "")) ? "main" : "", ages.ContainsKey((Service.Claude, added.Id)) ? "added" : "" }.Where(name => name != "")) : "";
        void Entered(string home, string session, long at) => File.AppendAllText(Path.Combine(home, "history.jsonl"), $"{{\"display\":\"x\",\"timestamp\":{at},\"sessionId\":\"{session}\"}}\n");
        static string Email(string address) => $"{{\"oauthAccount\":{{\"emailAddress\":\"{address}\"}}}}";
    }

    [Fact]
    public async Task The_widget_leaves_and_takes_a_silent_program_with_it()
    {
        Environment.SetEnvironmentVariable("FAKE_MODE", "hang");
        var asked = usage.Read(Service.Claude);
        Assert.True(SpinWait.SpinUntil(() => Started().Length == 1, 15000));
        usage.Dispose();
        WaitGone(Started()[0]);
        Assert.Equal(ReadingState.Error, (await asked).State);
        Assert.Equal(ReadingState.Error, (await usage.Read(Service.Claude)).State); // And nothing is started after it.
        Assert.Single(Started());
    }

    /// <summary>Windows ends the programs with the widget, even one that never answers and does not notice that its input is closed.</summary>
    [Fact]
    public async Task Nothing_outlives_a_widget_that_was_killed()
    {
        Environment.SetEnvironmentVariable("FAKE_MODE", "hang");
        using var widget = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "FakeCli.exe")) { ArgumentList = { "widget", Path.Combine(work, "bin", "claude.cmd"), work }, UseShellExecute = false, CreateNoWindow = true })!;
        Assert.True(SpinWait.SpinUntil(() => Started().Length == 1, 15000));
        var hanging = Started()[0];
        Assert.False(Gone(hanging));
        widget.Kill(); // Only it, not its tree.
        await widget.WaitForExitAsync();
        WaitGone(hanging);
    }

    [Fact]
    public void The_bill_of_a_day_goes_on_after_a_restart_and_begins_anew_at_midnight()
    {
        var path = Path.Combine(work, "expense", "expense.json");
        var now = new DateTime(2026, 12, 27, 20, 0, 0);
        var used = (Own: new Used(0, 0, 100, 200), Programs: new Used(0, 0, 0, 50));
        var first = Create();
        now = now.AddHours(1);
        used = (new(36, 1000, 110, 200), new(3.6, 500, 0, 60));
        first.Asked(Service.Codex);
        var written = File.GetLastWriteTimeUtc(path);
        first.Asked(Service.Claude);
        Assert.Equal(written, File.GetLastWriteTimeUtc(path)); // Not at every question.
        var (own, programs, _) = first.Today();
        Assert.Equal((36, .01, 110, 200, 1000, 0), (own.Processor, own.Share, own.Memory, own.MostMemory, own.Read, own.Traffic));
        Assert.Equal((3.6, .001, 0, 60, 500, 304 * 1024), (programs.Processor, programs.Share, programs.Memory, programs.MostMemory, programs.Read, programs.Traffic));
        first.Close();

        used = (new(0, 0, 100, 100), new(0, 0, 0, 0)); // Another process counts from zero.
        var second = Create();
        now = now.AddHours(1);
        used = (new(4, 10, 100, 100), new(0, 0, 0, 0));
        Assert.Equal((40, 1, 1), (second.Today().Own.Processor, second.Today().Questions[Service.Codex], second.Today().Questions[Service.Claude]));
        now = now.AddHours(4); // 22:00 and two hours after midnight.
        used = (new(12, 10, 100, 100), new(0, 0, 0, 0));
        Assert.Equal((4, 0), (second.Today().Own.Processor, second.Today().Questions.Values.Sum()));

        File.WriteAllText(path, "{broken");
        Assert.Equal(0, Create().Today().Questions.Values.Sum());

        Expense Create() => new(path, () => now, () => used, now);
    }

    private void Write(string text, params string[] place)
    {
        var path = Path.Combine([work, .. place]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private int[] Started() => [.. Directory.GetFiles(Starts).Select(file => int.Parse(Path.GetFileName(file).Split(' ')[2]))];
    private static void WaitGone(int id) => Assert.True(SpinWait.SpinUntil(() => Gone(id), 10000));
    private static bool Gone(int id)
    {
        try { using var process = Process.GetProcessById(id); return process.HasExited; }
        catch (ArgumentException) { return true; }
    }
}
