using System.Diagnostics;
using System.Text.Json;
using LimitsMeter.Core;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.Tests;

/// <summary>Claude and working Codex answer many questions of one start, and nothing stays when it is not needed.</summary>
public sealed class OpenProgramsTests : IDisposable
{
    private static readonly string[] Names = ["PATH", "FAKE_MODE", "FAKE_CALLS", "FAKE_STARTS", "CODEX_HOME", "CLAUDE_CONFIG_DIR", "USERPROFILE", "APPDATA", "LOCALAPPDATA"];
    private readonly string?[] before = [.. Names.Select(Environment.GetEnvironmentVariable)];
    private readonly string work = Directory.CreateTempSubdirectory("limits meter ").FullName;
    private readonly Usage usage;
    private string Starts => Path.Combine(work, "starts");
    private string BoardFile => Path.Combine(work, "limits.json");

    public OpenProgramsTests()
    {
        var bin = Directory.CreateDirectory(Path.Combine(work, "bin")).FullName;
        foreach (var name in new[] { "codex", "claude" }) File.WriteAllText(Path.Combine(bin, name + ".cmd"), $"@\"{Path.Combine(AppContext.BaseDirectory, "FakeCli.exe")}\" %*\r\n");
        foreach (var name in Names) Environment.SetEnvironmentVariable(name, null);
        foreach (var name in new[] { "USERPROFILE", "APPDATA", "LOCALAPPDATA" }) Environment.SetEnvironmentVariable(name, work);
        Environment.SetEnvironmentVariable("PATH", bin);
        Environment.SetEnvironmentVariable("FAKE_STARTS", Directory.CreateDirectory(Starts).FullName);
        SignIn(".claude", ".credentials.json", "a");
        SignIn(".codex", "auth.json", "a");
        usage = new Usage(Path.Combine(work, "data"), new SignIns(work, Environment.GetEnvironmentVariable), board: new Board(BoardFile));
    }

    public void Dispose()
    {
        usage.Dispose();
        for (var i = 0; i < Names.Length; i++) Environment.SetEnvironmentVariable(Names[i], before[i]);
        Directory.Delete(work, recursive: true);
    }

    [Theory]
    [InlineData(Service.Claude)]
    [InlineData(Service.Codex)]
    public async Task One_start_answers_until_something_changes(Service service)
    {
        usage.Keep(pause: false, codex: true);
        await Read(service, 10); // Ten minutes of work.
        var first = Assert.Single(Started(service));
        Assert.False(Gone(first));

        SignIn(service == Service.Claude ? ".claude" : ".codex", service == Service.Claude ? ".credentials.json" : "auth.json", "another");
        await Read(service, 2);
        Assert.Equal(2, Started(service).Length);
        WaitGone(first);

        File.AppendAllText(Path.Combine(work, "bin", service.ToString().ToLowerInvariant() + ".cmd"), "\r\n"); // Updated.
        await Read(service, 2);
        Assert.Equal(3, Started(service).Length);

        using (var fallen = Process.GetProcessById(Started(service)[^1])) { fallen.Kill(); fallen.WaitForExit(); }
        await Read(service, 2); // Answered all the same.
        Assert.Equal(4, Started(service).Length);

        usage.Keep(pause: true, codex: true);
        WaitGone(Started(service)[^1]);
        await Read(service, 1);
        Assert.Equal(5, Started(service).Length);
        WaitGone(Started(service)[^1]); // On pause nothing stays.

        usage.Keep(pause: false, codex: true);
        await Read(service, 1);
        var last = Started(service)[^1];
        Assert.False(Gone(last));
        usage.Dispose(); // The widget leaves.
        Assert.True(Gone(last));
        Assert.Equal(ReadingState.Error, (await usage.Read(service)).State); // And nothing is started after it.
        Assert.Equal(6, Started(service).Length);
    }

    [Fact]
    public async Task Codex_stays_only_while_it_works_and_every_account_of_Claude_has_its_own()
    {
        usage.Keep(pause: false, codex: true);
        await Read(Service.Codex, 2);
        usage.Keep(pause: false, codex: false);
        WaitGone(Assert.Single(Started(Service.Codex)));
        await Read(Service.Codex, 2);
        Assert.Equal(3, Started(Service.Codex).Length);
        Assert.All(Started(Service.Codex), WaitGone);

        var home = Account.New(Service.Claude, "Работа").HomeIn(work)!;
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(home.Folder).FullName, ".credentials.json"), "a");
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal("claude@example.com", (await usage.Read(Service.Claude)).Account);
            Assert.Equal(Path.GetFileName(home.Folder) + "@example.com", (await usage.Read(Service.Claude, home: home)).Account);
        }
        var both = Started(Service.Claude);
        Assert.Equal(2, both.Length);
        usage.Forget(home); // Removed: its files have to be free at once.
        Assert.True(Gone(both[1]));
        Assert.False(Gone(both[0]));
    }

    [Fact]
    public async Task They_leave_when_Busy_Eyebright_comes_and_return_when_it_goes()
    {
        usage.Keep(pause: false, codex: true);
        foreach (var service in new[] { Service.Claude, Service.Codex }) await Read(service, 1);
        await Task.Delay(1100);
        Board(0);
        foreach (var service in new[] { Service.Claude, Service.Codex })
        {
            Assert.True((await usage.Read(service)).Shared);
            WaitGone(Assert.Single(Started(service)));
        }
        Board(200);
        foreach (var service in new[] { Service.Claude, Service.Codex })
        {
            await Read(service, 3);
            Assert.Equal(2, Started(service).Length);
        }

        void Board(int ago)
        {
            string Utc(int back) => DateTime.UtcNow.AddSeconds(-back).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            File.WriteAllText(BoardFile, JsonSerializer.Serialize(new { format = 1, written_utc = Utc(ago), services = new[] { ("claude", "claude@example.com"), ("codex", null) }.Select(row => new
            {
                service = row.Item1, account = row.Item2, group = (string?)null, measured_utc = Utc(0), windows = new[] { new { name = "5h", left_percent = 50, resets_utc = (string?)null } },
            }) }));
        }
    }

    [Theory]
    [InlineData(Service.Claude, "login", ReadingState.SignIn)]
    [InlineData(Service.Codex, "login", ReadingState.SignIn)]
    [InlineData(Service.Codex, "no-account-reply", ReadingState.Ok)]
    public async Task One_that_does_not_answer_well_is_not_kept(Service service, string mode, ReadingState expected)
    {
        Environment.SetEnvironmentVariable("FAKE_MODE", mode);
        usage.Keep(pause: false, codex: true);
        Assert.Equal(expected, (await usage.Read(service)).State);
        Assert.All(Started(service), WaitGone);
    }

    /// <summary>Windows ends the programs with the widget, even one that never answers and does not notice that its input is closed.</summary>
    [Fact]
    public async Task Nothing_outlives_a_widget_that_was_killed()
    {
        Environment.SetEnvironmentVariable("FAKE_MODE", "hang");
        using var widget = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "FakeCli.exe")) { ArgumentList = { "widget", Path.Combine(work, "bin", "claude.cmd"), work }, UseShellExecute = false, CreateNoWindow = true })!;
        Assert.True(SpinWait.SpinUntil(() => Started(Service.Claude).Length == 1, 15000));
        var hanging = Started(Service.Claude)[0];
        Assert.False(Gone(hanging));
        widget.Kill(); // Only it, not its tree.
        await widget.WaitForExitAsync();
        WaitGone(hanging);
    }

    private void SignIn(string folder, string file, string text) => File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(work, folder)).FullName, file), text);

    private async Task Read(Service service, int times)
    {
        for (var i = 0; i < times; i++)
        {
            var row = await usage.Read(service);
            Assert.Equal((ReadingState.Ok, false, service.ToString().ToLowerInvariant() + "@example.com"), (row.State, row.Shared, row.Account));
        }
    }

    private int[] Started(Service service) => [.. Directory.GetFiles(Starts).Select(file => Path.GetFileName(file).Split(' ')).Where(name => name[1] == service.ToString().ToLowerInvariant() && name[3] is "-p" or "app-server")
        .OrderBy(name => long.Parse(name[0])).Select(name => int.Parse(name[2]))];
    private static void WaitGone(int id) => Assert.True(SpinWait.SpinUntil(() => Gone(id), 10000));
    private static bool Gone(int id)
    {
        try { using var process = Process.GetProcessById(id); return process.HasExited; }
        catch (ArgumentException) { return true; }
    }
}
