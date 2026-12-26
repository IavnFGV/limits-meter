using System.Text.Json;
using AppSupport;
using LimitsMeter.App;
using LimitsMeter.Core;

namespace LimitsMeter.Tests;

/// <summary>What a report tells about the work of the widget, and what it never tells.</summary>
public sealed class JournalTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("limits journal ").FullName;
    private readonly AppInfo app;

    public JournalTests() => app = new("limits-meter", "owner/sample", "Sample", folder, new BuildVersion(0, 2, 0, 5), null);

    public void Dispose() => Directory.Delete(folder, true);

    private Journal New(bool demo = false) => new(app) { Marks = RunLog.Marks(demo) };

    private JsonElement[] Lines(string operation) => [.. File.ReadAllLines(Path.Combine(folder, "events.jsonl"))
        .Select(line => JsonDocument.Parse(line).RootElement).Where(line => line.GetProperty("operation").GetString() == operation)];

    private static string? Of(JsonElement line, string field) => line.GetProperty("attributes").TryGetProperty(field, out var value) ? value.ToString() : null;

    [Fact]
    public void One_start_is_told_from_the_beginning_to_the_reason_of_the_end()
    {
        var log = new RunLog(New());
        log.Start("usual", "person");
        log.Ready();
        log.Ready();
        log.Leave("update");
        log.Leave("windows"); // The first reason counts.
        log.Exit();
        log.Exit();
        new RunLog(New(demo: true)).Start("demo", "person");
        Assert.Equal(("usual", "person"), (Of(Lines("start")[0], "mode"), Of(Lines("start")[0], "by")));
        Assert.Single(Lines("ready"));
        Assert.Equal("update", Of(Assert.Single(Lines("exit")), "reason"));
        Assert.Equal(Of(Lines("start")[0], "run"), Of(Lines("exit")[0], "run"));
        Assert.NotEqual(Of(Lines("start")[0], "run"), Of(Lines("start")[1], "run"));
        Assert.Equal((null, "True"), (Of(Lines("start")[0], "demo"), Of(Lines("start")[1], "demo")));
    }

    [Fact]
    public void The_choice_is_written_when_it_changes_and_without_anything_typed()
    {
        var log = new RunLog(New(demo: true));
        var settings = new Settings
        {
            CodexName = "Секретный", CodexColor = "#123456", ClaudeEater = @"C:\secret", ClaudeScene = Scene.Pasta, ClaudeFolders = [@"C:\Users\secret"], PeekKey = "Q",
            Accounts = [new Account(Service.Codex, "0000000a", "secret") { Email = "secret@example.com", OnCard = true }],
        };
        log.State(settings, SettingsFile.Read);
        log.State(settings with { CodexName = "Другой" }, SettingsFile.Read); // Not a thing to tell.
        Assert.Single(Lines("state"));
        log.State(settings with { Paused = true }, SettingsFile.Read);
        for (var share = 30; share < 60; share++) log.State(settings with { Paused = true, BoilerShare = share }, SettingsFile.Read);
        Assert.Equal(2, Lines("state").Length); // A slider is still being dragged.
        log.Exit();
        var last = Lines("state")[^1];
        Assert.Equal((3, "59"), (Lines("state").Length, Of(last, "boiler_share")));
        Assert.Equal(("codex 2, claude 1, antigravity 1", "pasta shaggy", "engine, off"), (Of(last, "accounts"), Of(last, "claude"), Of(last, "antigravity")));
        Assert.InRange(last.GetProperty("attributes").EnumerateObject().Count(), 10, 20); // Report Hub takes no more.
        foreach (var gone in new[] { "ecret", "Секрет", "Другой", "123456", "0000000a", "\"Q\"" }) Assert.DoesNotContain(gone, File.ReadAllText(Path.Combine(folder, "events.jsonl")));
    }

    [Fact]
    public void The_place_is_told_and_screens_only_when_they_change()
    {
        var screens = "1920x1080 100%";
        var log = new RunLog(New(demo: true), () => screens);
        log.Place(folder);
        log.ScreensChanged();
        Assert.Empty(Lines("session"));
        screens = "2560x1440 150%";
        log.ScreensChanged();
        Assert.Equal(screens, Of(Assert.Single(Lines("session")), "screens"));
        var place = Assert.Single(Lines("place"));
        Assert.All(new[] { "windows", "language", "disk", "codex", "claude", "antigravity" }, field => Assert.NotNull(Of(place, field)));
        Assert.DoesNotContain(Environment.UserName, place.GetProperty("attributes").ToString().Replace(Of(place, "run")!, ""));
        Assert.Matches(@"^\d+x\d+ \d+%", Native.Screens());
    }

    [Fact]
    public async Task Frequent_questions_are_told_only_when_something_is_new()
    {
        var told = new List<Call>();
        var calls = new Calls(told.Add);
        await Ask("Ok");
        await Ask("Ok");
        await Ask("SignIn");
        await Ask("SignIn", "0000000a"); // Another account has its own memory.
        await Ask("Ok");
        Assert.Equal(["Ok", "SignIn", "SignIn", "Ok"], told.Select(call => call.Result));
        Assert.Equal([false, false, true, false], told.Select(call => call.Added));

        Task<string> Ask(string answer, string who = "") => calls.Follow("poll", () => Task.FromResult(answer), text => (text, text == "Ok", null), often: true, who);
    }

    [Fact]
    public async Task A_long_question_is_told_at_its_beginning_and_a_failure_by_its_kind()
    {
        var log = new RunLog(New());
        var calls = new Calls(log.Tell);
        await calls.Follow("install_codex", async () => { await Task.Delay(1300); return true; }, _ => ("Ok", true, null));
        await Assert.ThrowsAsync<IOException>(() => calls.Follow("sign_in_codex", () => Task.FromException<bool>(new IOException("C:\\secret")), _ => ("Ok", true, null)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => calls.Follow("sign_in_codex", () => Task.FromCanceled<bool>(new(true)), _ => ("Ok", true, null)));
        Assert.Equal("install_codex", Of(Assert.Single(Lines("begin")), "what"));
        Assert.InRange(int.Parse(Of(Assert.Single(Lines("install_codex")), "ms")!), 1200, 60000);
        var signIns = Lines("sign_in_codex");
        Assert.Equal(("failed", "IOException", "succeeded", "Cancelled"), (signIns[0].GetProperty("status").GetString(), signIns[0].GetProperty("error").GetProperty("type").GetString(),
            signIns[1].GetProperty("status").GetString(), Of(signIns[1], "result")));
        Assert.DoesNotContain("secret", File.ReadAllText(Path.Combine(folder, "events.jsonl")));
    }

    [Fact]
    public void A_bench_has_its_own_lock_and_the_usual_widget_keeps_the_old_one()
    {
        Assert.Equal(@"Local\LimitsMeter", LimitsMeter.App.App.LockName(null));
        Assert.StartsWith(@"Local\LimitsMeter.", LimitsMeter.App.App.LockName(@"C:\bench"));
        Assert.Equal(LimitsMeter.App.App.LockName(@"C:\bench"), LimitsMeter.App.App.LockName(@"c:\BENCH"));
        Assert.NotEqual(LimitsMeter.App.App.LockName(@"C:\bench"), LimitsMeter.App.App.LockName(@"C:\other"));
    }
}
