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
    private readonly Cli cli = new(dataFolder);

    public async Task<Dictionary<Service, Reading>> ReadAll(CancellationToken stop = default)
    {
        var answers = await Task.WhenAll(LimitModel.Services.Select(service => Read(service, stop)));
        return LimitModel.Services.Zip(answers).ToDictionary(pair => pair.First, pair => pair.Second);
    }

    public async Task<Reading> Read(Service service, CancellationToken stop = default)
    {
        if (Cli.Find(service) is not { } path) return new Reading(State: ReadingState.Missing);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(40));
        try { return service == Service.Codex ? await ReadCodex(path, limit.Token) : await ReadClaude(path, limit.Token); }
        catch (Exception error) when (!stop.IsCancellationRequested && error is OperationCanceledException or IOException or JsonException
            or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { return new Reading(); }
    }

    // ------------------------------------------------------------------ Codex
    private async Task<Reading> ReadCodex(string path, CancellationToken stop)
    {
        await using var talk = cli.Start(path, "app-server");
        await talk.Say("""{"id":1,"method":"initialize","params":{"clientInfo":{"name":"limits-meter","version":"1"}}}""");
        while (await talk.Process.StandardOutput.ReadLineAsync(stop) is { } line)
        {
            if (Parse(line) is not { } message || !message.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number) continue;
            var failed = message.TryGetProperty("error", out var error);
            if (id.GetInt32() == 1)
            {
                if (failed) break;
                await talk.Say("""{"method":"initialized"}""");
                await talk.Say("""{"id":2,"method":"account/rateLimits/read"}""");
            }
            else if (id.GetInt32() == 2)
            {
                if (!failed) return FromCodex(message.GetProperty("result").GetProperty("rateLimits"));
                var signIn = Regex.IsMatch(error.TryGetProperty("message", out var text) ? text.ToString() : "", "auth|log ?in", RegexOptions.IgnoreCase);
                return new Reading(State: signIn ? ReadingState.SignIn : ReadingState.Error);
            }
        }
        return new Reading();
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
            if (answer.TryGetProperty("result", out var text) && FromClaude(text.ToString(), DateTime.Now) is { State: ReadingState.Ok } row) return row;
        }
        var status = Parse(await cli.Run(path, "auth status", stop));
        var signedOut = status is { } known && known.TryGetProperty("loggedIn", out var signedIn) && signedIn.ValueKind == JsonValueKind.False;
        return new Reading(State: signedOut ? ReadingState.SignIn : ReadingState.Error);
    }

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
