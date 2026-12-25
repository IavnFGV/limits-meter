using System.IO;
using System.Text.Json;
using LimitsMeter.Core;

namespace LimitsMeter.Tests;

public sealed class LimitsFileTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "limits-file-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<string, Reading> answers = [];
    private long now = 1_800_000_000;
    private static readonly Account Work = new(Service.Codex, "00000001", "работа <b>");

    private string Target => Path.Combine(folder, "limits.json");

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private Reading Good(double? week, double? hours) => new(week, now + 400000, hours, now + 9000, State: ReadingState.Ok, Account: "anna@example.com");

    private (Meter Meter, LimitsFile File) Create(params Service[] shown)
    {
        var meter = new Meter(false, () => now, services => Task.FromResult(services.ToDictionary(service => service, service => answers[service.ToString()])),
            () => Task.FromResult(new Dictionary<Service, long>()), null, account => Task.FromResult(answers[account.Name]));
        meter.Show(shown);
        var file = new LimitsFile(Target, meter);
        meter.Changed += () => file.Save();
        return (meter, file);
    }

    private JsonElement[] Rows() => [.. JsonDocument.Parse(File.ReadAllText(Target)).RootElement.GetProperty("services").EnumerateArray()];

    private static string Names(IEnumerable<JsonElement> rows) =>
        string.Join(" ", rows.Select(row => row.GetProperty("service").GetString() + (row.TryGetProperty("group", out var group) ? $"/{group}" : "")));

    [Fact]
    public void Every_service_account_and_group_is_written_after_a_poll()
    {
        answers["Codex"] = Good(94, 86.04);
        answers["Antigravity"] = Good(48, null) with { Other = new(85, now + 500000, 60, null) };
        answers[Work.Name] = Good(20, 0);
        var (meter, _) = Create(Service.Codex, Service.Antigravity);
        meter.Use([new Account(Service.Codex, OnCard: true), Work, new Account(Service.Antigravity, OnCard: true)]);
        Assert.False(File.Exists(Target)); // Nothing is known yet.
        meter.Tick();

        var text = File.ReadAllText(Target);
        var root = JsonDocument.Parse(text).RootElement;
        Assert.Equal((1, "2027-01-15T08:00:00Z"), (root.GetProperty("format").GetInt32(), root.GetProperty("written_utc").GetString()));
        Assert.DoesNotContain("example.com", text);
        var rows = Rows();
        Assert.Equal("codex codex antigravity/Gemini antigravity/Claude + GPT", Names(rows));
        Assert.Equal("""[{"name":"5h","left_percent":86,"resets_utc":"2027-01-15T10:30:00Z"},{"name":"week","left_percent":94,"resets_utc":"2027-01-19T23:06:40Z"}]""", rows[0].GetProperty("windows").GetRawText());
        Assert.Equal((JsonValueKind.Null, true, "2027-01-15T08:00:00Z"), (rows[0].GetProperty("account").ValueKind, rows[0].GetProperty("main").GetBoolean(), rows[0].GetProperty("measured_utc").GetString()));
        Assert.Equal((Work.Name, false), (rows[1].GetProperty("account").GetString(), rows[1].GetProperty("main").GetBoolean()));
        Assert.Equal(1, rows[2].GetProperty("windows").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, rows[3].GetProperty("windows")[0].GetProperty("resets_utc").ValueKind);
        Assert.Equal([Target], Directory.GetFiles(folder)); // The temporary one has taken its place.
    }

    [Fact]
    public void A_service_that_is_off_and_a_hidden_account_leave_at_once()
    {
        answers["Codex"] = answers["Claude"] = answers[Work.Name] = Good(50, 40);
        var (meter, _) = Create(Service.Codex, Service.Claude);
        var main = new Account(Service.Codex, OnCard: true);
        meter.Use([main, Work]);
        meter.Tick();
        Assert.Equal("codex codex claude", Names(Rows()));
        meter.Use([main, Work with { Quick = false }]);
        Assert.Equal("codex claude", Names(Rows()));
        meter.Use([main with { Name = "дом" }, Work with { Quick = false }]);
        Assert.Equal("дом", Rows()[0].GetProperty("account").GetString());
        meter.Show([Service.Claude]);
        Assert.Equal("claude", Names(Rows()));
    }

    [Fact]
    public void A_failed_poll_keeps_the_numbers_with_their_time_and_a_lost_sign_in_does_not()
    {
        answers["Codex"] = Good(50, 40);
        var (meter, _) = Create(Service.Codex);
        meter.Tick();
        var before = File.ReadAllText(Target);
        answers["Codex"] = new(State: ReadingState.Error);
        foreach (var _ in new[] { 1, 2 })
        {
            now += 7200; // Longer than the widget itself keeps showing them.
            meter.Tick();
        }
        Assert.Equal(before, File.ReadAllText(Target));
        answers["Codex"] = new(State: ReadingState.SignIn);
        meter.RefreshNow();
        Assert.Empty(Rows());
    }

    [Fact]
    public void A_file_that_cannot_be_written_waits_for_the_next_change()
    {
        answers["Codex"] = Good(50, 40);
        Directory.CreateDirectory(Target); // Its place is taken.
        var (meter, file) = Create(Service.Codex);
        meter.Tick();
        Assert.Equal(50, meter.Model[Service.Codex].Now.Weekly);
        Assert.False(file.Save());
        Directory.Delete(Target);
        Assert.True(file.Save());
        Assert.Equal("codex", Names(Rows()));
    }

    [Fact]
    public void A_damaged_file_is_replaced_and_the_one_of_the_last_time_stays_until_the_first_answer()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Target, "{broken");
        answers["Codex"] = Good(50, 40);
        var (meter, file) = Create(Service.Codex);
        file.Save();
        Assert.Equal("{broken", File.ReadAllText(Target));
        meter.Tick();
        Assert.Equal("codex", Names(Rows()));
    }

    [Fact]
    public void The_demo_writes_nothing()
    {
        var meter = new Meter(true, () => now, _ => throw new InvalidOperationException(), () => throw new InvalidOperationException());
        Assert.True(new LimitsFile(Target, meter).Save());
        Assert.False(Directory.Exists(folder));
    }
}
