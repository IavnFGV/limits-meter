using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.Core;

/// <summary>
/// Asks the official programs how much is left. They use their own sign-in; tokens are never read here.
/// Codex: app-server, request account/rateLimits/read. Claude: control request get_usage, which does not call the model.
/// Antigravity: agy usage, also without a model.
/// </summary>
/// <param name="board">Null: nobody else asks, so the programs are always started here.</param>
public sealed class Usage(string dataFolder, SignIns? signIns = null, Calls? calls = null, Board? board = null) : IDisposable
{
    public const string AntigravityArguments = "usage --output-format json";
    /// <summary>Otherwise every start leaves one more log in the folder of the program.</summary>
    private const string WithoutLog = "--log-file NUL ";
    /// <summary>Every flag keeps the question free: no session, no tools, no user settings, and no money to spend.</summary>
    private const string ClaudeFree = " --no-session-persistence --safe-mode --tools \"\" --max-budget-usd 0.0001";
    public const string ClaudeArguments = "-p --input-format stream-json --output-format stream-json --verbose" + ClaudeFree;
    /// <summary>For a version that does not know the control request. This command reads all sessions of the last week, which may be gigabytes.</summary>
    public const string ClaudeOldArguments = "-p /usage --output-format json" + ClaudeFree;
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly TimeSpan AccountWait = TimeSpan.FromSeconds(3);
    private readonly Calls calls = calls ?? Calls.Nobody;
    private readonly Cli cli = new(dataFolder, signIns);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> accounts = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string Folder, string? Account), (TimeSpan At, Reading Row)> rare = new();
    private readonly SignIns signIns = signIns ?? SignIns.Usual;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(Service, string Folder), (string Stamp, string Name)> owners = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(Service, string Folder), Reading> own = new();
    private string? heavy;
    private OpenPrograms? programs;
    private OpenPrograms Programs => LazyInitializer.EnsureInitialized(ref programs, () => new(cli, key => !paused && (key.Service != Service.Codex || codexWorks)));
    private volatile bool paused = true, codexWorks;

    /// <summary>What may stay open: nothing on pause, and codex only while it works, because npm cannot update an open program.</summary>
    public void Keep(bool pause, bool codex)
    {
        (paused, codexWorks) = (pause, codex);
        Programs.Look();
    }

    public void Dispose() => cli.Leave();

    /// <summary>Changes with the sign-in and with the program. npm leaves the script as it is and changes the package.</summary>
    private static string? StampOf(string path, string? signIn, string package) => signIn == null ? null
        : string.Join('|', signIn, VersionOf(path), new FileInfo(Path.Combine(Path.GetDirectoryName(path)!, "node_modules", package, "package.json")) is { Exists: true } file ? VersionOf(file.FullName) : "");
    internal static readonly TimeSpan Rarely = TimeSpan.FromMinutes(30);
    internal TimeSpan ClaudeWait { get; init; } = TimeSpan.FromSeconds(20);
    internal Func<TimeSpan> Clock { get; init; } = () => TimeSpan.FromMilliseconds(Environment.TickCount64);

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
            if (service == Service.Antigravity || Cli.Find(service) is not { } path) return null; // It does not tell the account.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            try
            {
                return await calls.Follow($"account_{Name(service)}", async () => service == Service.Codex ? await CodexAccount(path, timeout.Token)
                    : await ClaudeAccount(path, null, timeout.Token), Known);
            }
            catch (Exception error) when (!stop.IsCancellationRequested && CliFailure(error)) { return null; }
        }
    }

    /// <param name="home">Where another account is signed in; null is the usual sign-in of the program.</param>
    public async Task<Reading> Read(Service service, CancellationToken stop = default, Home? home = null) =>
        (await calls.Follow($"poll_{Name(service)}", () => Ask(service, stop, home),
            answer => (answer.Row.Shared ? "Board" : answer.Row.State.ToString(), answer.Row.State == ReadingState.Ok, answer.Why), often: true, home?.Folder ?? "")).Row;

    /// <returns>Why: the kind of the failure, when the program has not answered at all.</returns>
    private async Task<(Reading Row, string? Why)> Ask(Service service, CancellationToken stop, Home? home)
    {
        if (FromBoard(service, home) is { } ready)
        {
            _ = Programs.Leave(KeyOf(service, home));
            return (ready, null);
        }
        if (Cli.Find(service) is not { } path) return (new Reading(State: ReadingState.Missing), null);
        var stamp = StampOf(service, home);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(40));
        try
        {
            var row = service switch
            {
                Service.Codex => await ReadCodex(path, home, stamp, limit.Token),
                Service.Claude => await ReadClaude(path, home, stamp, limit.Token),
                _ => await ReadAntigravity(path, home, limit.Token),
            };
            stop.ThrowIfCancellationRequested();
            if (row.State == ReadingState.Ok)
            {
                own[KeyOf(service, home)] = row;
                if (row.Account != null && stamp != null) owners[KeyOf(service, home)] = (stamp, row.Account);
            }
            return (row, null);
        }
        catch (Exception error) when (!stop.IsCancellationRequested && CliFailure(error)) { return (new Reading(), error is OperationCanceledException ? "Timeout" : error.GetType().Name); }
    }

    /// <summary>
    /// What Busy Eyebright has measured for this very account. Whose sign-in it is, the program itself has to tell once,
    /// and again after the file with the sign-in has changed: the numbers of somebody else must not get into this history.
    /// </summary>
    public Reading? FromBoard(Service service, Home? home)
    {
        if (board == null || home != null && service != Service.Claude) return null;
        string? account = null;
        if (service != Service.Antigravity) // It has never told the account of the usual sign-in.
        {
            if (!owners.TryGetValue(KeyOf(service, home), out var owner) || owner.Stamp != StampOf(service, home)) return null;
            account = owner.Name;
        }
        if (board.Of(service, service == Service.Claude ? account : null) is not { } row) return null;
        if (own.TryGetValue(KeyOf(service, home), out var last) && last.Observed > row.Observed && last.Account == account) row = last; // Never back to an older number.
        return row with { Account = account, Shared = true };
    }

    private (Service, string) KeyOf(Service service, Home? home) => (service, home?.Folder ?? signIns.Main(service));

    /// <summary>Changes with every sign-in. Only the time and the size are looked at.</summary>
    public string? StampOf(Service service, Home? home) =>
        new FileInfo(Path.Combine(KeyOf(service, home).Item2, service == Service.Codex ? "auth.json" : ".credentials.json")) is { Exists: true } file ? VersionOf(file.FullName) : null;

    /// <summary>What the program says about its version. It is only for the journal.</summary>
    public async Task<string?> VersionOf(Service service)
    {
        if (Cli.Find(service) is not { } path) return null;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            return await calls.Follow($"version_{Name(service)}", async () => Regex.Match(await cli.Run(path, "--version", null, limit.Token), @"\d{1,6}(\.\d{1,6}){1,3}(-[a-z]{1,10}(\.\d{1,6})?)?") is { Success: true, Value: var version } ? version : null,
                version => (version ?? "Unknown", version != null, null));
        }
        catch (Exception error) when (CliFailure(error)) { return null; }
    }

    internal static string Name(Service service) => service.ToString().ToLowerInvariant();

    /// <summary>Whose account it is stays here.</summary>
    private static (string, bool, string?) Known(string? account) => (account == null ? "Unknown" : "Ok", true, null);

    // ------------------------------------------------------------------ Codex
    private Task<Reading> ReadCodex(string path, Home? home, string? signIn, CancellationToken stop) =>
        Programs.Ask(KeyOf(Service.Codex, home), path, "app-server", home, StampOf(path, signIn, @"@openai\codex"), Timeout.InfiniteTimeSpan, (session, until) => AskCodex(session, accountOnly: false, until), stop);

    private async Task<string?> CodexAccount(string path, CancellationToken stop)
    {
        await using var talk = cli.Start(path, "app-server");
        return (await AskCodex(new(talk, null), accountOnly: true, stop)).Row.Account;
    }

    private static async Task<(Reading Row, After After)> AskCodex(OpenPrograms.Session session, bool accountOnly, CancellationToken stop)
    {
        var talk = session.Talk;
        var first = session.Number;
        session.Number += 3;
        if (session.Begun) await Questions();
        else await talk.Say($$$$"""{"id":{{{{first}}}},"method":"initialize","params":{"clientInfo":{"name":"limits-meter","version":"1"}}}""");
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
                switch (request - first)
                {
                    case 0:
                        if (failed) return (new Reading(), After.Close);
                        await talk.Say("""{"method":"initialized"}""");
                        session.Begun = true;
                        await Questions();
                        break;
                    case 1:
                        accountAnswered = true;
                        if (!failed && Property(message, "result") is { } result && Property(result, "account") is { } profile)
                            account = Identity(profile, "email");
                        if (accountOnly) return (new Reading(Account: account), After.Close);
                        break;
                    case 2:
                        if (failed)
                        {
                            var signIn = Regex.IsMatch(Property(error, "message")?.ToString() ?? "", "auth|log ?in", RegexOptions.IgnoreCase);
                            return (new Reading(State: signIn ? ReadingState.SignIn : ReadingState.Error), After.Close);
                        }
                        if (Property(message, "result") is not { } reply || Property(reply, "rateLimits") is not { ValueKind: JsonValueKind.Object } rateLimits)
                            return (new Reading(), After.Close);
                        limits = FromCodex(rateLimits);
                        if (limits.State != ReadingState.Ok) return (limits, After.Close);
                        // Replies can arrive in either order. Once the limits are in, the optional lookup gets a short deadline.
                        waiting.CancelAfter(AccountWait);
                        break;
                }
                if (limits != null && accountAnswered) break;
            }
        }
        catch (Exception error) when (limits != null && CliFailure(error)) { } // Keep valid limits if the optional lookup fails.
        return limits is { } row ? (row with { Account = account }, accountAnswered ? After.Keep : After.Close) : (new Reading(), After.AskNew);

        async Task Questions()
        {
            await talk.Say($$$"""{"id":{{{first + 1}}},"method":"account/read","params":{"refreshToken":false}}""");
            if (!accountOnly) await talk.Say($$$"""{"id":{{{first + 2}}},"method":"account/rateLimits/read"}""");
        }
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
        // They come as a text: "134.1147520000".
        if (Property(limits, "credits") is { } credits && Property(credits, "unlimited") is not { ValueKind: JsonValueKind.True }
            && double.TryParse(Property(credits, "balance")?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var balance) && balance > 0) row = row with { Credits = balance };
        return Done(row);
    }

    // ------------------------------------------------------------------ Claude
    private async Task<Reading> ReadClaude(string path, Home? home, string? signIn, CancellationToken stop)
    {
        // If some version takes the question for ordinary work, it would spend the quota on every poll.
        // One such answer is enough: that version is not asked again.
        if (await Spends(Service.Claude, path, stop)) return new Reading(State: ReadingState.Old);
        if (heavy != VersionOf(path) && await AskClaude(path, home, signIn, stop) is { } row)
            return row.State == ReadingState.Error && await ClaudeStatus(path, home, stop) is (false, _) ? new Reading(State: ReadingState.SignIn) : row;
        return await AskOldClaude(path, home, stop);
    }

    /// <summary>
    /// One program, only control requests and never a message of a user, so there is nothing for the model to answer.
    /// It is an inner question of the program, not described for its users.
    /// </summary>
    /// <returns>Null: this version does not know the question or has not answered.</returns>
    private async Task<Reading?> AskClaude(string path, Home? home, string? signIn, CancellationToken stop)
    {
        try { return await Programs.Ask(KeyOf(Service.Claude, home), path, ClaudeArguments, home, StampOf(path, signIn, @"@anthropic-ai\claude-code"), ClaudeWait, Ask, stop); }
        catch (Exception error) when (!stop.IsCancellationRequested && CliFailure(error)) { return null; }

        async Task<(Reading? Row, After After)> Ask(OpenPrograms.Session session, CancellationToken until)
        {
            if (session.Begun) await Question();
            else await Say("""{"subtype":"initialize"}""");
            while (await session.Talk.Process.StandardOutput.ReadLineAsync(until) is { } line)
            {
                if (Parse(line) is not { } message) continue;
                var type = Identity(message, "type");
                if (type == "assistant" || type == "result" && (Number(message, "num_turns") > 0 || Number(message, "total_cost_usd") > 0))
                    return (await NeverAgain(Service.Claude, path), After.Close);
                if (type != "control_response" || Property(message, "response") is not { } reply || Identity(reply, "request_id") != session.Number.ToString(CultureInfo.InvariantCulture)) continue;
                if (Identity(reply, "subtype") != "success" || Property(reply, "response") is not { } body) return (null, After.AskNew);
                if (!session.Begun)
                {
                    (session.Begun, session.Account) = (true, Property(body, "account") is { } profile ? Identity(profile, "email") : null);
                    await Question();
                    continue;
                }
                if (Property(body, "session") is { ValueKind: JsonValueKind.Object } spent && Number(spent, "total_cost_usd") > 0) return (await NeverAgain(Service.Claude, path), After.Close);
                // Without a network the program is still good. Signed out or with a key instead of a plan it is of no use.
                if (Property(body, "rate_limits") is not { ValueKind: JsonValueKind.Object } limits)
                    return (new Reading(), Property(body, "rate_limits_available") is { ValueKind: JsonValueKind.True } ? After.Keep : After.Close);
                if (FromClaude(limits) is not { State: ReadingState.Ok } row) return (null, After.AskNew);
                row = row with { Account = session.Account };
                if (Property(body, "behaviors") is not { ValueKind: JsonValueKind.Object }) return (row, After.Keep);
                // It has not understood skip_behaviors and has read all the sessions, just as /usage does.
                heavy = VersionOf(path);
                rare[(home?.Folder ?? "", session.Account)] = (Clock(), row);
                return (row, After.Close);
            }
            return (null, After.AskNew);

            Task Question() => Say("""{"subtype":"get_usage","skip_behaviors":true}""");
            Task Say(string request) => session.Talk.Say($$$"""{"type":"control_request","request_id":"{{{++session.Number}}}","request":{{{request}}}}""");
        }
    }

    /// <summary>Between two such questions the last answer is given again, with the time when it was received.</summary>
    private async Task<Reading> AskOldClaude(string path, Home? home, CancellationToken stop)
    {
        var (signedIn, account) = await ClaudeStatus(path, home, stop);
        if (signedIn == false) return new Reading(State: ReadingState.SignIn);
        var key = (home?.Folder ?? "", account);
        if (rare.TryGetValue(key, out var last) && Clock() - last.At < Rarely) return last.Row;
        var asked = Clock();
        rare[key] = (asked, new Reading()); // A failure waits too.
        if (Parse(await cli.Run(path, ClaudeOldArguments, home, stop)) is not { } answer) return new Reading();
        if (Number(answer, "num_turns") > 0 || Number(answer, "total_cost_usd") > 0) return await NeverAgain(Service.Claude, path);
        var row = answer.TryGetProperty("result", out var text) ? FromClaude(text.ToString(), DateTime.Now) : new Reading();
        if (row.State == ReadingState.Ok) row = row with { Account = account };
        rare[key] = (asked, row);
        return row;
    }

    private async Task<string?> ClaudeAccount(string path, Home? home, CancellationToken stop) =>
        (await ClaudeStatus(path, home, stop)).Account;

    /// <returns>SignedIn is null when the program has not told.</returns>
    private async Task<(bool? SignedIn, string? Account)> ClaudeStatus(string path, Home? home, CancellationToken stop) =>
        Parse(await cli.Run(path, "auth status", home, stop)) is not { } status ? default : Property(status, "loggedIn") switch
        {
            { ValueKind: JsonValueKind.True } => (true, Identity(status, "email")),
            { ValueKind: JsonValueKind.False } => (false, null),
            _ => default,
        };

    /// <summary>The same numbers as /usage prints: whole percents and whole minutes, or the rows of the history would not go on evenly.</summary>
    public static Reading FromClaude(JsonElement limits)
    {
        var (shorter, shortReset) = Window("five_hour");
        var (weekly, weeklyReset) = Window("seven_day");
        return Done(new Reading(weekly, weeklyReset, shorter, shortReset));

        (double?, long?) Window(string name)
        {
            if (Property(limits, name) is not { ValueKind: JsonValueKind.Object } window || Number(window, "utilization") is not { } used) return (null, null);
            return (Left(Math.Ceiling(used)), DateTimeOffset.TryParse(Identity(window, "resets_at"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
                ? WholeMinute(time.ToUnixTimeSeconds()) : null);
        }
    }

    internal static long? WholeMinute(long? time) => (time + 30) / 60 * 60;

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

    // ------------------------------------------------------------------ Antigravity
    private async Task<Reading> ReadAntigravity(string path, Home? home, CancellationToken stop)
    {
        if (await Spends(Service.Antigravity, path, stop)) return new Reading(State: ReadingState.Old);
        var (output, errors) = await RunAntigravity(path, AntigravityArguments, home, stop);
        if (Parse(output) is { } answer)
        {
            if (Number(answer, "num_turns") > 0) return await NeverAgain(Service.Antigravity, path);
            if (FromAntigravity(answer) is { State: ReadingState.Ok } row)
                // The records of the main account have always been without a name. Others need it, or all would be one series.
                return home == null ? row : await AntigravityAccount(path, home, stop) is { } account ? row with { Account = account } : new Reading();
        }
        if (errors.Contains("sign in", StringComparison.OrdinalIgnoreCase)) return new Reading(State: ReadingState.SignIn);
        // A version before this command or this format.
        return new Reading(State: Regex.IsMatch(errors, "unknown (command|flag)|flag provided but not defined", RegexOptions.IgnoreCase) ? ReadingState.Old : ReadingState.Error);
    }

    private async Task<(string Output, string Errors)> RunAntigravity(string path, string arguments, Home? home, CancellationToken stop)
    {
        var answer = await cli.RunBoth(path, WithoutLog + arguments, home, stop);
        return answer.Errors.Contains("log-file", StringComparison.OrdinalIgnoreCase) ? await cli.RunBoth(path, arguments, home, stop) : answer; // A version without this flag.
    }

    /// <summary>"Signed in as name@example.com (Google OAuth)." The account of a folder does not change by itself, so one answer is enough.</summary>
    private async Task<string?> AntigravityAccount(string path, Home home, CancellationToken stop)
    {
        if (accounts.TryGetValue(home.Folder, out var known)) return known;
        return await AntigravityLogin(path, home, stop) is { } name ? accounts[home.Folder] = name : null;
    }

    private async Task<string?> AntigravityLogin(string path, Home? home, CancellationToken stop)
    {
        var (output, errors) = await RunAntigravity(path, "login --status", home, stop);
        return Regex.Match(output + errors, @"[^\s<(]+@[^\s>)]+") is { Success: true, Value: var name } ? name : null;
    }

    /// <summary>
    /// The same as Read, but the main account of Antigravity is named too. Only for showing: its records in the history have no name.
    /// </summary>
    public async Task<Reading> ReadNamed(Service service, Home? home = null, CancellationToken stop = default)
    {
        var row = await Read(service, stop, home);
        if (service != Service.Antigravity || row is not { State: ReadingState.Ok, Account: null } || Cli.Find(service) is not { } path) return row;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        try { return row with { Account = await calls.Follow("account_antigravity", () => AntigravityLogin(path, home, limit.Token), Known, who: home?.Folder ?? "") }; }
        catch (Exception error) when (!stop.IsCancellationRequested && CliFailure(error)) { return row; }
    }

    /// <summary>After a sign-in it may be somebody else.</summary>
    public void Forget(Home home)
    {
        Task.Run(() => Programs.Leave(KeyOf(home.Service, home))).Wait(TimeSpan.FromSeconds(4)); // Its files are going to be removed.
        accounts.TryRemove(home.Folder, out _);
        owners.TryRemove(KeyOf(home.Service, home), out _);
        own.TryRemove(KeyOf(home.Service, home), out _);
        foreach (var key in rare.Keys.Where(key => key.Folder == home.Folder)) rare.TryRemove(key, out _);
    }

    /// <summary>The limits of its own models, Gemini, and in Other those of the models of other companies, which are counted separately.</summary>
    public static Reading FromAntigravity(JsonElement answer)
    {
        var (row, others) = (new Reading(), new Reading(State: ReadingState.Ok));
        if (Property(answer, "command") is not { } command || Property(command, "data") is not { } data
            || Property(data, "groups") is not { ValueKind: JsonValueKind.Array } groups) return row;
        foreach (var group in groups.EnumerateArray())
        {
            if (Property(group, "buckets") is not { ValueKind: JsonValueKind.Array } buckets) continue;
            foreach (var bucket in buckets.EnumerateArray())
            {
                if (Identity(bucket, "id") is not { } id || Number(bucket, "remaining_fraction") is not { } part) continue;
                var left = Math.Round(Math.Clamp(part, 0, 1) * 100, 1);
                long? reset = DateTimeOffset.TryParse(Identity(bucket, "reset_time"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time.ToUnixTimeSeconds() : null;
                var window = Identity(bucket, "window");
                if (id.StartsWith("gemini", StringComparison.OrdinalIgnoreCase)) row = Put(row);
                else others = Put(others);

                Reading Put(Reading into) => window switch
                {
                    "weekly" => into with { Weekly = left, WeeklyReset = reset },
                    "5h" => into with { Short = left, ShortReset = reset },
                    _ => into,
                };
            }
        }
        return Done(others is { Weekly: null, Short: null } ? row : row with { Other = others });
    }

    // ------------------------------------------------------------------ tools
    /// <summary>This very file of the program has once taken the question for work and spent the quota.</summary>
    private async Task<bool> Spends(Service service, string path, CancellationToken stop) =>
        File.Exists(GuardOf(service)) && await File.ReadAllTextAsync(GuardOf(service), stop) == VersionOf(path);

    private async Task<Reading> NeverAgain(Service service, string path)
    {
        await File.WriteAllTextAsync(GuardOf(service), VersionOf(path), CancellationToken.None);
        return new Reading(State: ReadingState.Old);
    }

    private string GuardOf(Service service) => Path.Combine(dataFolder, $"{service.ToString().ToLowerInvariant()}-not-supported.txt");

    private static string VersionOf(string path)
    {
        var file = new FileInfo(path);
        return FormattableString.Invariant($"{path}|{file.Length}|{file.LastWriteTimeUtc.Ticks}");
    }

    internal static bool CliFailure(Exception error) => error is OperationCanceledException or IOException or JsonException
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
        var folders = new Dictionary<Service, string>
        {
            [Service.Codex] = Path.Combine(SignIns.Usual.Main(Service.Codex), "sessions"),
            [Service.Claude] = Path.Combine(SignIns.Usual.Main(Service.Claude), "projects"),
            [Service.Antigravity] = Path.Combine(SignIns.Usual.Main(Service.Antigravity), ".gemini", "antigravity-cli", "conversations"),
        };
        var ages = new Dictionary<Service, long>();
        foreach (var (service, folder) in folders)
            if (Age(folder, DateTime.UtcNow, service == Service.Antigravity ? "*.db*" : "*.jsonl") is { } age) ages[service] = age;
        return ages;
    }

    public static long? Age(string folder, DateTime now, string files = "*.jsonl")
    {
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            var latest = new DirectoryInfo(folder).EnumerateFiles(files, options).Select(file => file.LastWriteTimeUtc).DefaultIfEmpty().Max();
            return latest == default ? null : Math.Max(0, (long)(now - latest).TotalSeconds);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }
}
