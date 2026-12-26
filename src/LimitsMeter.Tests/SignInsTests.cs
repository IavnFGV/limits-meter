using LimitsMeter.Core;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.Tests;

/// <summary>Whose spending it was: made-up folders in the shape of the real ones. Every request writes a million tokens for $20.</summary>
public sealed class SignInsTests : IDisposable
{
    private static readonly long Now = At("2026-12-24T12:00:00Z");
    private readonly string user = Directory.CreateTempSubdirectory("signins").FullName;
    private readonly Prices prices = new();
    private int count;
    public void Dispose()
    {
        foreach (var link in Directory.GetDirectories(user, "projects", SearchOption.AllDirectories).Where(folder => new DirectoryInfo(folder).LinkTarget != null)) Directory.Delete(link);
        Directory.Delete(user, recursive: true);
    }

    private static long At(string time) => DateTimeOffset.Parse(time).ToUnixTimeSeconds();
    private SignIns Computer => new(user, _ => null);
    private string Ledger => Path.Combine(user, "data", "spending.csv");

    private string Claude(string session, string time) => "{\"type\":\"assistant\",\"sessionId\":\"" + session + "\",\"timestamp\":\"" + time + "\",\"requestId\":\"r\",\"message\":{\"id\":\"m" + count++
        + "\",\"model\":\"claude-opus-5-6\",\"usage\":{\"output_tokens\":1000000}}}\n";
    private static string Entered(string session, string time) => "{\"display\":\"SECRET\",\"timestamp\":" + At(time) * 1000 + ",\"sessionId\":\"" + session + "\"}\n";

    private void Write(string file, params string[] lines)
    {
        file = Path.Combine(user, file);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.AppendAllText(file, string.Concat(lines));
    }

    private void SignIn(string folder, string email, string? file = null) => Write(file ?? Path.Combine(folder, ".claude.json"), "{\"oauthAccount\":{\"emailAddress\":\"" + email + "\"}}");

    private void Link(string from, string to)
    {
        using var made = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd", $"/c mklink /J \"{Path.Combine(user, from)}\" \"{Path.Combine(user, to)}\"") { CreateNoWindow = true })!;
        made.WaitForExit();
        Assert.Equal(0, made.ExitCode);
    }

    private Spending Read(long now, IEnumerable<string>? more = null)
    {
        var spending = new Spending(Ledger);
        foreach (var (signIn, email) in Computer.ClaudeEmails([], more)) spending.Saw(signIn, now, email);
        spending.Scan(Computer.Folders([], more), now);
        return spending;
    }

    private double Of(Spending spending, Service service, string? email) => Math.Round(spending.Total(service, 0, prices, new(email)).Dollars, 6);

    [Fact]
    public void Accounts_of_a_launcher_with_common_logs_are_told_apart()
    {
        SignIn(".claude", "main@example.com", ".claude.json");
        SignIn(".claude-accounts/a", "a@example.com");
        SignIn(".claude-accounts/b", "b@example.com");
        Directory.CreateDirectory(Path.Combine(user, ".claude/projects/one"));
        Link(".claude-accounts/a/projects", ".claude/projects");
        Link(".claude-accounts/b/projects", ".claude/projects");
        Write(".claude/history.jsonl", Entered("s1", "2026-12-24T08:00:00Z"));
        Write(".claude-accounts/a/history.jsonl", Entered("s2", "2026-12-24T08:00:00Z"));
        Write(".claude-accounts/b/history.jsonl", "not json\n", Entered("s2", "2026-12-24T10:00:00Z")); // The session went on under another account.
        Directory.CreateDirectory(Path.Combine(user, ".claude-accounts/b/session-env/s3"));
        Write(".claude/projects/one/s1.jsonl", Claude("s1", "2026-12-24T08:01:00Z"));
        Write(".claude/projects/one/s2.jsonl", Claude("s2", "2026-12-24T08:01:00Z"), Claude("s2", "2026-12-24T09:59:00Z"), Claude("s2", "2026-12-24T10:01:00Z"));
        Write(".claude/projects/one/s2/subagents/agent-1.jsonl", Claude("other", "2026-12-24T08:02:00Z")); // A helper of the session.
        Write(".claude/projects/one/s3.jsonl", Claude("s3", "2026-12-24T08:01:00Z"));
        Write(".claude/projects/one/s4.jsonl", Claude("s4", "2026-12-24T08:01:00Z"));

        Assert.Single(Computer.Folders([]), folder => folder.Service == Service.Claude);
        Read(Now);
        foreach (var spending in new[] { new Spending(Ledger), Read(Now) }) // Also after a restart.
        {
            Assert.Equal((20.0, 60.0, 40.0, 20.0), (Of(spending, Service.Claude, "main@example.com"), Of(spending, Service.Claude, "A@example.com"), Of(spending, Service.Claude, "b@example.com"), Of(spending, Service.Claude, null)));
            Assert.Equal(140, spending.Total(Service.Claude, 0, prices).Dollars, 6);
            Assert.Equal(4, spending.Accounts(Service.Claude).Count);
        }
        Assert.DoesNotContain("SECRET", File.ReadAllText(Ledger));
    }

    [Fact]
    public void The_main_folder_of_claude_stays_when_a_launcher_chooses_another()
    {
        var own = Path.Combine(user, ".claude");
        string Main(string? chosen) => new SignIns(user, name => name == "CLAUDE_CONFIG_DIR" ? chosen : null).Main(Service.Claude);
        Assert.Equal(own, Main(null));
        Assert.Equal(own, Main(own));
        Assert.Equal(own, Main(Path.Combine(user, ".claude-accounts", "a")));
        var moved = Path.Combine(user, "moved");
        Assert.Equal(moved, Main(moved));
        SignIn(".claude", "main@example.com", ".claude.json");
        Assert.Equal(moved, Main(moved)); // The name alone may be left from a sign-in that is gone.
        Write(".claude/.credentials.json", "{}");
        Assert.Equal(own, Main(moved));
        SignIn(".claude-accounts/a", "a@example.com");
        var emails = new SignIns(user, name => name == "CLAUDE_CONFIG_DIR" ? Path.Combine(user, ".claude-accounts", "a") : null).ClaudeEmails([]).Select(item => item.Email);
        Assert.Equal(["a@example.com", "main@example.com"], emails.Order());
    }

    [Fact]
    public void Separate_logs_belong_to_their_folder_and_others_can_be_named_by_hand()
    {
        SignIn(".claude", "main@example.com", ".claude.json");
        Write(".claude/projects/one/s1.jsonl", Claude("s1", "2026-12-24T08:00:00Z"));
        SignIn("elsewhere", "far@example.com");
        Write("elsewhere/projects/one/s2.jsonl", Claude("s2", "2026-12-24T08:00:00Z"));
        Assert.Equal(["main@example.com"], Read(Now).Accounts(Service.Claude));
        Assert.Equal(20, Of(Read(Now, [Path.Combine(user, "elsewhere"), "not a full path"]), Service.Claude, "far@example.com"));
    }

    [Fact]
    public async Task One_folder_with_several_accounts_is_divided_by_the_time_of_the_sign_in()
    {
        Write(".claude/projects/one/s1.jsonl", Claude("s1", "2026-12-01T08:00:00Z"), Claude("s1", "2026-12-11T08:00:00Z"), Claude("s1", "2026-12-21T08:00:00Z"));
        var costs = new Costs(new Spending(Ledger), prices, () => Computer.Folders([]), _ => Task.FromResult<string?>(null), () => Now);
        HistorySample Record(string time, string? email) => new(At(time), new(Weekly: 50, State: ReadingState.Ok, Account: email));
        costs.Recall(Path.Combine(user, ".claude"), [Record("2026-12-10T00:00:00Z", "a@example.com"), Record("2026-12-12T00:00:00Z", null), Record("2026-12-20T00:00:00Z", "b@example.com"),
            Record("2026-12-20T12:00:00Z", "of another folder")], At("2026-12-20T06:00:00Z"));
        await costs.Refresh(looking: true);
        Assert.Equal((20.0, 20.0, 20.0), (costs.Total(Service.Claude, 0, new("a@example.com")).Dollars, costs.Total(Service.Claude, 0, new("b@example.com")).Dollars, costs.Total(Service.Claude, 0, new(null)).Dollars));

        // After two months the requests are put together, but not of different accounts.
        var later = new Spending(Ledger);
        later.Scan(Computer.Folders([]), Now + 90 * 86400);
        Assert.Equal((20.0, 20.0, 20.0), (Of(later, Service.Claude, "a@example.com"), Of(later, Service.Claude, "b@example.com"), Of(later, Service.Claude, null)));
    }

    [Fact]
    public void Codex_names_the_account_in_the_log_itself()
    {
        static string Session(string account, string time, int total) => "{\"type\":\"session_meta\",\"payload\":{\"creator_account_id\":\"" + account + "\"}}\n{\"type\":\"turn_context\",\"payload\":{\"model\":\"gpt-6.2-sol\"}}\n"
            + "{\"timestamp\":\"" + time + "\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"output_tokens\":" + total + "},\"last_token_usage\":{\"output_tokens\":1000000}}}}\n";
        Write(".codex/sessions/1.jsonl", Session("one", "2026-12-01T00:00:00Z", 1)); // Before anybody looked who was signed in.
        Write(".codex/sessions/2.jsonl", Session("one", "2026-12-11T00:00:00Z", 2));
        Write(".codex/sessions/3.jsonl", Session("two", "2026-12-21T00:00:00Z", 3));
        Write(".codex/sessions/4.jsonl", Session("three", "2026-12-02T00:00:00Z", 4));
        var spending = new Spending(Ledger);
        var home = SignIns.KeyOf(Path.Combine(user, ".codex"));
        Assert.True(spending.Saw(home, At("2026-12-10T00:00:00Z"), "a@example.com"));
        Assert.True(spending.Saw(home, At("2026-12-20T00:00:00Z"), "b@example.com"));
        Assert.False(spending.Saw(home, At("2026-12-19T00:00:00Z"), "a@example.com")); // An answer that came late.
        spending.Scan(Computer.Folders([]), Now);
        Assert.Equal((20.0, 10.0, 10.0), (Of(spending, Service.Codex, "a@example.com"), Of(spending, Service.Codex, "b@example.com"), Of(spending, Service.Codex, null)));
        Assert.DoesNotContain(",one", File.ReadAllText(Ledger));
    }

    [Fact]
    public void Records_of_the_old_version_get_their_account_and_are_not_counted_twice()
    {
        SignIn(".claude", "main@example.com", ".claude.json");
        Write(".claude/projects/one/s1.jsonl", Claude("s1", "2026-12-24T08:00:00Z"), Claude("s1", "2026-12-24T09:00:00Z"));
        Read(Now);
        var old = File.ReadAllLines(Ledger).Where(line => !line.StartsWith("login")).Select(line => line.Split(',') is var parts && parts[0] == "spent" ? string.Join(',', parts[..13]) + ","
            : parts[0] == "log" ? string.Join(',', parts[..4]) : line);
        File.WriteAllLines(Ledger, old.ToArray());
        Assert.Equal(40, new Spending(Ledger).Total(Service.Claude, 0, prices).Dollars, 6);
        var spending = Read(Now);
        Assert.Equal((40.0, 0.0), (Of(spending, Service.Claude, "main@example.com"), Of(spending, Service.Claude, null)));
        Assert.Equal(40, spending.Total(Service.Claude, 0, prices).Dollars, 6);
    }
}
