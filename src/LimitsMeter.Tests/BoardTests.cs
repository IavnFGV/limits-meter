using System.Text.Json;
using LimitsMeter.Core;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.Tests;

/// <summary>Busy Eyebright asks for everybody, and the widget takes its numbers while it is there.</summary>
public sealed class BoardTests : IDisposable
{
    private static readonly string[] Names = ["PATH", "FAKE_MODE", "FAKE_CALLS", "CODEX_HOME", "CLAUDE_CONFIG_DIR", "USERPROFILE", "APPDATA", "LOCALAPPDATA"];
    private readonly string?[] before = [.. Names.Select(Environment.GetEnvironmentVariable)];
    private readonly string work = Directory.CreateTempSubdirectory("limits meter ").FullName;
    private long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60 * 60;
    private string Place => Path.Combine(work, "limits.json");

    public void Dispose()
    {
        for (var i = 0; i < Names.Length; i++) Environment.SetEnvironmentVariable(Names[i], before[i]);
        Directory.Delete(work, recursive: true);
    }

    private static string Utc(long at) => DateTimeOffset.FromUnixTimeSeconds(at).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");

    private static object Row(string service, string? account, long measured, double hours, double week, long? reset = null, string? group = null, double? credits = null)
    {
        var row = new Dictionary<string, object?>
        {
            ["service"] = service, ["account"] = account, ["group"] = group, ["measured_utc"] = Utc(measured),
            ["windows"] = new object[] { new { name = "5h", left_percent = hours, resets_utc = reset is { } at ? Utc(at) : null }, new { name = "week", left_percent = week, resets_utc = (string?)null } },
        };
        if (credits != null) row["credits"] = credits;
        return row;
    }

    private void Write(long written, params object[] rows) => File.WriteAllText(Place, JsonSerializer.Serialize(new { format = 1, written_utc = Utc(written), services = rows }));

    [Fact]
    public void Takes_the_row_of_the_account_with_its_own_time()
    {
        var board = new Board(Place, () => now);
        Assert.Null(board.Of(Service.Codex)); // No file at all.
        Write(now - 20, Row("claude", "Anna@example.com", now - 60, 80, 70, now + 7199), Row("codex", null, now - 600, 41.5, 60, now + 7199, credits: 134.1),
            Row("antigravity", null, now - 60, 77, 48, group: "Gemini"), Row("antigravity", null, now - 60, 60, 85.3, group: "Claude + GPT"), Row("somebody new", null, now, 1, 1));
        // The minute of the reset is whole, as in the history.
        Assert.Equal(new Reading(70, null, 80, now + 7200, now - 60, ReadingState.Ok), board.Of(Service.Claude, "anna@example.com"));
        Assert.Null(board.Of(Service.Claude, "boris@example.com"));
        Assert.Equal(new Reading(60, null, 41.5, now + 7199, now - 600, ReadingState.Ok) { Credits = 134.1 }, board.Of(Service.Codex));
        var antigravity = board.Of(Service.Antigravity)!;
        Assert.Equal((48, 77, 85.3, 60), (antigravity.Weekly, antigravity.Short, antigravity.Other!.Weekly, antigravity.Other.Short));

        now += 61;
        Assert.NotNull(board.Of(Service.Codex)); // Nobody works with it, so an old number is still true.
        Assert.Null(board.Of(Service.Codex, within: Board.Recent)); // But it is not an answer to a question.
        Assert.NotNull(board.Of(Service.Claude, "anna@example.com"));
        now += 100;
        Assert.Null(board.Of(Service.Claude, "anna@example.com")); // Not written for three minutes: nobody is there.
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"format\":2,\"written_utc\":\"NOW\",\"services\":[ROW]}")]
    [InlineData("{\"format\":1,\"written_utc\":\"NOW\",\"services\":[ROW")]
    [InlineData("{\"format\":1,\"written_utc\":\"NOW\",\"services\":[ROW,{\"service\":\"claude\"}]}")]
    [InlineData("{\"format\":1,\"written_utc\":\"NOW\",\"services\":[ROW,7]}")]
    [InlineData("{\"format\":1,\"written_utc\":5,\"services\":[ROW]}")]
    [InlineData("{\"format\":\"1\",\"written_utc\":\"NOW\",\"services\":[ROW]}")]
    public void A_strange_file_is_as_good_as_none(string text)
    {
        var board = new Board(Place, () => now);
        Write(now, Row("codex", null, now, 50, 50));
        Assert.NotNull(board.Of(Service.Codex));
        File.WriteAllText(Place, text.Replace("NOW", Utc(now)).Replace("ROW", JsonSerializer.Serialize(Row("codex", null, now, 50, 50))));
        File.SetLastWriteTimeUtc(Place, DateTime.UtcNow.AddSeconds(1)); // Written a minute later in life, here within one tick of the clock.
        Assert.Null(board.Of(Service.Codex));
        Write(now, Row("codex", null, now, 49, 50));
        File.SetLastWriteTimeUtc(Place, DateTime.UtcNow.AddSeconds(2));
        Assert.Equal(49, board.Of(Service.Codex)!.Short); // And it is taken again when it is whole.
    }

    [Fact]
    public async Task Programs_are_not_started_while_the_board_knows_the_numbers()
    {
        var bin = Directory.CreateDirectory(Path.Combine(work, "bin")).FullName;
        foreach (var name in new[] { "codex", "claude", "agy" }) File.WriteAllText(Path.Combine(bin, name + ".cmd"), $"@\"{Path.Combine(AppContext.BaseDirectory, "FakeCli.exe")}\" %*\r\n");
        foreach (var name in Names) Environment.SetEnvironmentVariable(name, name.StartsWith("FAKE") || name.EndsWith("HOME") || name.EndsWith("DIR") ? null : work);
        foreach (var (folder, file) in new[] { (".codex", "auth.json"), (".claude", ".credentials.json") })
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(work, folder)).FullName, file), "a");
        var usage = new Usage(Path.Combine(work, "data"), new SignIns(work, Environment.GetEnvironmentVariable), board: new Board(Place));
        var home = Account.New(Service.Claude, "Работа").HomeIn(work)!;
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(home.Folder).FullName, ".credentials.json"), "a");
        var second = Path.GetFileName(home.Folder) + "@example.com";

        Fill();
        Programs(false);
        Assert.Equal((ReadingState.Ok, 11), await Read(Service.Antigravity)); // The usual sign-in never had a name.
        Assert.Equal(ReadingState.Missing, (await Read(Service.Codex)).State); // Whose numbers these are, is not known yet.
        Programs(true);
        Assert.Equal((ReadingState.Ok, 0), await Read(Service.Codex));
        Assert.Equal((ReadingState.Ok, 90), await Read(Service.Claude));
        Assert.Equal((ReadingState.Ok, 90), await Read(Service.Claude, home));
        await Task.Delay(1100); // The numbers of the board are newer now.
        Fill();
        Programs(false);
        var row = await usage.Read(Service.Codex);
        Assert.Equal((22, "codex@example.com", true), (row.Short, row.Account, row.Shared));
        Assert.Equal((ReadingState.Ok, 33), await Read(Service.Claude));
        Assert.Equal((ReadingState.Ok, 44), await Read(Service.Claude, home));

        // Somebody else may have signed in: the program has to tell who.
        File.WriteAllText(Path.Combine(work, ".claude", ".credentials.json"), "another");
        Assert.Equal(ReadingState.Missing, (await Read(Service.Claude)).State);
        Assert.Equal((ReadingState.Ok, 44), await Read(Service.Claude, home));
        // The board is closed.
        now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Write(now - 200, Row("codex", null, now, 22, 60));
        Assert.Equal(ReadingState.Missing, (await Read(Service.Codex)).State);
        Programs(true);
        Assert.Equal((ReadingState.Ok, 0), await Read(Service.Codex));

        void Programs(bool there) => Environment.SetEnvironmentVariable("PATH", there ? bin : work);
        void Fill()
        {
            now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            Write(now, Row("codex", null, now, 22, 60), Row("claude", "claude@example.com", now, 33, 60), Row("claude", second, now, 44, 60), Row("antigravity", null, now, 11, 60, group: "Gemini"));
        }
        async Task<(ReadingState State, double? Short)> Read(Service service, Home? where = null) => await usage.Read(service, home: where) is var answer ? (answer.State, answer.Short) : default;
    }

    [Fact]
    public void The_row_goes_on_when_the_source_changes_and_a_repeated_number_is_not_news()
    {
        var file = Path.Combine(work, "history.csv");
        var history = new History(file, now);
        var (started, left, reset) = (0, 90.0, now + 9000);
        Reading? ready = null; // What the board says.
        var ages = new Dictionary<Service, long> { [Service.Claude] = 0 };
        var meter = new Meter(false, () => now, _ =>
        {
            if (ready == null) started++;
            var row = ready is { } given ? given with { Account = "a@example.com", Shared = true }
                : new Reading(50, now + 90000 - now % 60, left, reset, now, ReadingState.Ok, "a@example.com");
            return Task.FromResult(new Dictionary<Service, Reading> { [Service.Claude] = row });
        }, () => throw new InvalidOperationException(), history, sight: _ => Task.FromResult(new Sight(ages.ToDictionary(item => (item.Key, ""), item => item.Value),
            ready == null ? new Dictionary<(Service, string), Reading>() : new() { [(Service.Claude, "")] = ready with { Account = "a@example.com", Shared = true } })));
        meter.Show([Service.Claude]);
        var week = now + 90000 - now % 60;

        Work(10, board: false);
        Assert.InRange(started, 2, 3); // Once in five minutes.
        started = 0;
        Work(20, board: true);
        Assert.Equal(0, started);
        Assert.Equal(1, meter.Model[Service.Claude].Pace(now)!.Value, 1); // The same pace as before.
        Work(10, board: false);
        Assert.InRange(started, 1, 3);

        Assert.Equal(["a@example.com"], history.Accounts(Service.Claude));
        var rows = history.AllSamples(Service.Claude);
        Assert.Equal(rows.Select(row => row.At).Order(), rows.Select(row => row.At));
        Assert.All(rows.Zip(rows.Skip(1)), pair => Assert.InRange((pair.First.Reading.Short - pair.Second.Reading.Short)!.Value, 1, 6)); // No number twice, no long gap.
        Assert.Equal(rows.Count, new History(file, now).AllSamples(Service.Claude).Count);

        // Nobody works, the board measures every ten minutes: the widget starts nothing, and the numbers keep their time.
        ages.Clear();
        ready = Measure();
        Pass(31); // The last percent of the work.
        (started, ready) = (0, Measure());
        var points = history.AllSamples(Service.Claude).Count;
        for (var i = 0; i < 3; i++)
        {
            Pass(599);
            Assert.Equal(ready.Observed, meter.Model[Service.Claude].GoodAt);
            Assert.Null(meter.Model[Service.Claude].Age(now));
            ready = Measure();
            Pass(31);
            Assert.Equal(ready.Observed, meter.Model[Service.Claude].GoodAt); // Noticed in half a minute.
        }
        Assert.Equal((0, points), (started, history.AllSamples(Service.Claude).Count));

        // Somebody works, and the limit renews: the widget lets the board be the first, and asks itself when the board is late.
        (ages[Service.Claude], reset) = (0, now + 330);
        ready = Measure();
        Pass(300);
        ready = Measure();
        Pass(50);
        (reset, left) = (now + 9000, 100);
        ready = Measure();
        Pass(330);
        Assert.Equal(0, started);
        ready = null;
        Pass(60);
        Assert.Equal(1, started);

        Reading Measure() => new(50, week, left, reset, now, ReadingState.Ok);
        void Work(int minutes, bool board)
        {
            for (var i = 0; i < minutes; i++)
            {
                left--;
                ready = board ? Measure() : null;
                Pass(60);
            }
        }
        void Pass(int seconds)
        {
            for (var end = now + seconds; now < end; now++) meter.Tick();
        }
    }
}
