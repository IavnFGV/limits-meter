using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LimitsMeter.Core;

/// <summary>
/// Asks the official programs how much is left. They use their own sign-in; tokens are never read here.
/// Codex: app-server, request account/rateLimits/read. Claude: -p /usage, a built-in command that does not call the model.
/// </summary>
public sealed class Usage(string dataFolder)
{
    /// <summary>Every flag keeps the question free: no session, no tools, no user settings, and no money to spend.</summary>
    public const string ClaudeArguments = "-p /usage --output-format json --no-session-persistence --safe-mode --tools \"\" --max-budget-usd 0.0001";
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly TimeSpan AccountWait = TimeSpan.FromSeconds(3);
    private readonly Cli cli = new(dataFolder);

    public async Task<Dictionary<Service, Reading>> ReadAll(IReadOnlyList<Service> services, CancellationToken stop = default)
    {
        var answers = await Task.WhenAll(services.Select(service => Read(service, stop)));
        return services.Zip(answers).ToDictionary(pair => pair.First, pair => pair.Second);
    }

    /// <summary>Checks signed-in identities without requesting quota readings.</summary>
    public async Task<Dictionary<Service, string>> ReadAccounts(CancellationToken stop = default)
    {
        var answers = await Task.WhenAll(LimitModel.Services.Select(async service => (Service: service, Account: await ReadAccount(service))));
        stop.ThrowIfCancellationRequested();
        return answers.Where(item => item.Account != null).ToDictionary(item => item.Service, item => item.Account!);

        async Task<string?> ReadAccount(Service service)
        {
            if (Cli.Find(service) is not { } path) return null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            try
            {
                return service == Service.Codex ? (await ReadCodex(path, timeout.Token, accountOnly: true)).Account
                    : await ClaudeAccount(path, timeout.Token);
            }
            catch (Exception error) when (!stop.IsCancellationRequested && CliFailure(error)) { return null; }
        }
    }

    public async Task<Reading> Read(Service service, CancellationToken stop = default)
    {
        if (Cli.Find(service) is not { } path) return new Reading(State: ReadingState.Missing);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(40));
        try
        {
            var row = service == Service.Codex ? await ReadCodex(path, limit.Token) : await ReadClaude(path, limit.Token);
            stop.ThrowIfCancellationRequested();
            return row;
        }
        catch (Exception error) when (!stop.IsCancellationRequested && CliFailure(error)) { return new Reading(); }
    }

    // ------------------------------------------------------------------ Codex
    private async Task<Reading> ReadCodex(string path, CancellationToken stop, bool accountOnly = false)
    {
        await using var talk = cli.Start(path, "app-server");
        await talk.Say("""{"id":1,"method":"initialize","params":{"clientInfo":{"name":"limits-meter","version":"1"}}}""");
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(stop);
        string? account = null;
        var accountAnswered = false;
        Reading? limits = null;
        try
        {
            while (await talk.Process.StandardOutput.ReadLineAsync(waiting.Token) is { } line)
            {
                if (Parse(line) is not { } message || message.TryGetProperty("method", out _)
                    || !message.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var request)) continue;
                var failed = message.TryGetProperty("error", out var error);
                switch (request)
                {
                    case 1:
                        if (failed) return new Reading();
                        await talk.Say("""{"method":"initialized"}""");
                        await talk.Say("""{"id":2,"method":"account/read","params":{"refreshToken":false}}""");
                        if (!accountOnly) await talk.Say("""{"id":3,"method":"account/rateLimits/read"}""");
                        break;
                    case 2:
                        accountAnswered = true;
                        if (!failed && Property(message, "result") is { } result && Property(result, "account") is { } profile)
                            account = Identity(profile, "email");
                        if (accountOnly) return new Reading(Account: account);
                        break;
                    case 3:
                        if (failed)
                        {
                            var signIn = Regex.IsMatch(Property(error, "message")?.ToString() ?? "", "auth|log ?in", RegexOptions.IgnoreCase);
                            return new Reading(State: signIn ? ReadingState.SignIn : ReadingState.Error);
                        }
                        if (Property(message, "result") is not { } reply || Property(reply, "rateLimits") is not { ValueKind: JsonValueKind.Object } rateLimits)
                            return new Reading();
                        limits = FromCodex(rateLimits);
                        if (limits.State != ReadingState.Ok) return limits;
                        // Replies can arrive in either order. Once the limits are in, the optional lookup gets a short deadline.
                        waiting.CancelAfter(AccountWait);
                        break;
                }
                if (limits != null && accountAnswered) break;
            }
        }
        catch (Exception error) when (limits != null && CliFailure(error)) { } // Keep valid limits if the optional lookup fails.
        return limits is { } row ? row with { Account = account } : new Reading();
    }

    public static Reading FromCodex(JsonElement limits)
    {
        var row = new Reading();
        foreach (var name in new[] { "primary", "secondary" })
        {
            if (!limits.TryGetProperty(name, out var window) || window.ValueKind != JsonValueKind.Object) continue;
            var used = Number(window, "usedPercent");
            var reset = (long?)Number(window, "resetsAt");
            // Plans differ in what is primary, so the length decides.
            row = Number(window, "windowDurationMins") switch
            {
                10080 => row with { Weekly = Left(used), WeeklyReset = reset },
                300 => row with { Short = Left(used), ShortReset = reset },
                _ => row,
            };
        }
        return Done(row);
    }

    // ------------------------------------------------------------------ Claude
    private async Task<Reading> ReadClaude(string path, CancellationToken stop)
    {
        // If some version takes /usage for an ordinary question, it would spend the quota on every poll.
        // One such answer is enough: that version is not asked again.
        var file = new FileInfo(path);
        var version = FormattableString.Invariant($"{path}|{file.Length}|{file.LastWriteTimeUtc.Ticks}");
        var guard = Path.Combine(dataFolder, "claude-not-supported.txt");
        if (File.Exists(guard) && await File.ReadAllTextAsync(guard, stop) == version) return new Reading(State: ReadingState.Old);
        if (Parse(await cli.Run(path, ClaudeArguments, stop)) is { } answer)
        {
            if (Number(answer, "num_turns") > 0 || Number(answer, "total_cost_usd") > 0)
            {
                await File.WriteAllTextAsync(guard, version, CancellationToken.None);
                return new Reading(State: ReadingState.Old);
            }
            if (answer.TryGetProperty("result", out var text) && FromClaude(text.ToString(), DateTime.Now) is { State: ReadingState.Ok } row)
            {
                using var waiting = CancellationTokenSource.CreateLinkedTokenSource(stop);
                waiting.CancelAfter(AccountWait);
                try { return row with { Account = await ClaudeAccount(path, waiting.Token) }; }
                catch (Exception error) when (CliFailure(error)) { }
                return row;
            }
        }
        var status = Parse(await cli.Run(path, "auth status", stop));
        var signedOut = status is { } known && known.TryGetProperty("loggedIn", out var signedIn) && signedIn.ValueKind == JsonValueKind.False;
        return new Reading(State: signedOut ? ReadingState.SignIn : ReadingState.Error);
    }

    private async Task<string?> ClaudeAccount(string path, CancellationToken stop) =>
        Parse(await cli.Run(path, "auth status", stop)) is { } status && Property(status, "loggedIn") is { ValueKind: JsonValueKind.True }
            ? Identity(status, "email") : null;

    public static Reading FromClaude(string text, DateTime now)
    {
        var (shorter, shortReset) = Window("Current session");
        var (weekly, weeklyReset) = Window(@"Current week \(all models\)");
        return Done(new Reading(weekly, weeklyReset, shorter, shortReset));

        (double?, long?) Window(string title)
        {
            var match = Regex.Match(text, $@"^{title}\s*:\s*(\d+(?:\.\d+)?)% used(?:.*?resets ([^(\r\n]+))?", RegexOptions.Multiline);
            return !match.Success ? (null, null) : (Left(double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)),
                match.Groups[2].Success ? ResetTime(match.Groups[2].Value, now) : null);
        }
    }

    /// <summary>"Dec 17, 9:50pm", "Dec 22 at 9pm" or "1:30am", in local time.</summary>
    public static long? ResetTime(string text, DateTime now)
    {
        var clean = Regex.Replace(Regex.Replace(text, @"\s+at\s+", ", "), @"\s+", " ").Trim();
        foreach (var format in new[] { "MMM d, h:mmtt", "MMM d, htt", "h:mmtt", "htt" })
        {
            var dated = format.StartsWith("MMM");
            // The year is added before parsing: Feb 29 does not exist in every year.
            foreach (var year in new[] { now.Year, now.Year + 1 })
            {
                var value = dated ? $"{year} {clean}" : now.ToString("yyyy MMM d, ", English) + clean;
                if (!DateTime.TryParseExact(value, dated ? "yyyy " + format : "yyyy MMM d, " + format, English, DateTimeStyles.AssumeLocal, out var time)) continue;
                if (!dated && time < now.AddMinutes(-5)) time = time.AddDays(1);
                if (time < now.AddDays(-60)) continue; // It means January of the next year.
                return new DateTimeOffset(time).ToUnixTimeSeconds();
            }
        }
        return null;
    }

    // ------------------------------------------------------------------ tools
    private static bool CliFailure(Exception error) => error is OperationCanceledException or IOException or JsonException
        or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception;

    private static JsonElement? Property(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) ? value : null;

    private static string? Identity(JsonElement item, string name) =>
        Property(item, name) is { ValueKind: JsonValueKind.String } value && value.GetString()?.Trim() is { Length: > 0 } text ? text : null;

    private static Reading Done(Reading row) => row.Weekly == null && row.Short == null ? new Reading()
        : row with { Observed = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), State = ReadingState.Ok };

    private static double? Left(double? used) => used is { } value ? 100 - Math.Clamp(value, 0, 100) : null;

    private static double? Number(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

    private static JsonElement? Parse(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>When each program last wrote to its session files. Only file times are looked at, never what is inside.</summary>
public static class Activity
{
    public static Dictionary<Service, long> Ages()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var folders = new Dictionary<Service, string>
        {
            [Service.Codex] = Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(home, ".codex"), "sessions"),
            [Service.Claude] = Path.Combine(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Path.Combine(home, ".claude"), "projects"),
        };
        var ages = new Dictionary<Service, long>();
        foreach (var (service, folder) in folders)
            if (Age(folder, DateTime.UtcNow) is { } age) ages[service] = age;
        return ages;
    }

    public static long? Age(string folder, DateTime now)
    {
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            var latest = new DirectoryInfo(folder).EnumerateFiles("*.jsonl", options).Select(file => file.LastWriteTimeUtc).DefaultIfEmpty().Max();
            return latest == default ? null : Math.Max(0, (long)(now - latest).TotalSeconds);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }
}
