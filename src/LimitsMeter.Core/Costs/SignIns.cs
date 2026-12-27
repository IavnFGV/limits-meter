using System.Text.Json;

namespace LimitsMeter.Core.Costs;

/// <summary>Where one sign-in of a program keeps its logs.</summary>
/// <param name="SignIn">Key of the folder with the settings of the sign-in; 0 is not known.</param>
/// <param name="Sessions">Set when several sign-ins of Claude write into this one folder.</param>
public sealed record LogFolder(Service Service, string Path, ulong SignIn = 0, ClaudeSessions? Sessions = null);

/// <summary>Finds the folders of all sign-ins. How they are laid out is a matter of habit: README tells what is expected here.</summary>
/// <param name="user">The folder of the user.</param>
/// <param name="variable">Reads the environment.</param>
public sealed class SignIns(string user, Func<string, string?> variable)
{
    /// <summary>LIMITS_METER_HOME is for repeating a failure beside the real sign-ins without reading them: docs/bench.md.</summary>
    public static readonly SignIns Usual = new(Environment.GetEnvironmentVariable("LIMITS_METER_HOME") is { Length: > 0 } other ? Path.GetFullPath(other)
        : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable);

    public static ulong KeyOf(string folder) => LogReader.Key(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).ToLowerInvariant());

    /// <summary>The folder of the usual sign-in, which the program takes when nobody tells it another one.</summary>
    public string Main(Service service) => service switch
    {
        Service.Codex => Set("CODEX_HOME") ?? Path.Combine(user, ".codex"),
        Service.Claude => ClaudeOwn ? Path.Combine(user, ".claude") : Set("CLAUDE_CONFIG_DIR") ?? Path.Combine(user, ".claude"),
        _ => user,
    };

    /// <summary>
    /// The variable is set, but only to choose what Claude starts with: launchers with several accounts change it, and the first account stays in .claude.
    /// The main account of the widget must not turn into another one with every such choice, so the variable is left out for it.
    /// </summary>
    public bool ClaudeOwn => Set("CLAUDE_CONFIG_DIR") is { } chosen && !Same(chosen, Path.Combine(user, ".claude"))
        && (Same(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(chosen)) ?? "", Path.Combine(user, ".claude-accounts"))
            || File.Exists(Path.Combine(user, ".claude", ".credentials.json")) && EmailIn(Path.Combine(user, ".claude.json")) != null);

    internal static bool Same(string one, string two)
    {
        try { return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(one)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(two)), StringComparison.OrdinalIgnoreCase); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException) { return false; }
    }

    private static string? EmailIn(string settings)
    {
        try
        {
            using var file = JsonDocument.Parse(File.ReadAllBytes(settings));
            return file.RootElement.TryGetProperty("oauthAccount", out var account) && account.ValueKind == JsonValueKind.Object
                && account.TryGetProperty("emailAddress", out var address) && address.ValueKind == JsonValueKind.String && address.GetString()?.Trim() is { Length: > 0 } email ? email : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { return null; }
    }

    private string? Set(string name) => variable(name) is { Length: > 0 } value ? value : null;

    /// <param name="homes">Folders of the widget with more sign-ins.</param>
    /// <param name="more">Folders of Claude named by the user in the settings.</param>
    public IReadOnlyList<LogFolder> Folders(IEnumerable<Home> homes, IEnumerable<string>? more = null)
    {
        var result = new List<LogFolder>();
        var added = homes.ToLookup(home => home.Service, home => home.Folder);
        foreach (var home in added[Service.Codex].Prepend(Main(Service.Codex)))
            foreach (var name in new[] { "sessions", "archived_sessions" }) result.Add(new(Service.Codex, Path.Combine(home, name), KeyOf(home)));
        foreach (var home in added[Service.Antigravity].Prepend(Main(Service.Antigravity)))
            result.Add(new(Service.Antigravity, Path.Combine(home, ".gemini", "antigravity-cli", "conversations"), KeyOf(home)));

        foreach (var (projects, sharing) in ClaudePlaces(homes, more))
            result.Add(sharing.Length == 1 ? new(Service.Claude, projects, KeyOf(sharing[0])) : new(Service.Claude, projects, 0, new ClaudeSessions(sharing)));
        return result;
    }

    /// <summary>Launchers with several accounts often link the logs of all of them to one place, to have one list of sessions.</summary>
    internal IEnumerable<(string Projects, string[] Sharing)> ClaudePlaces(IEnumerable<Home> homes, IEnumerable<string>? more) =>
        ClaudeHomes(homes.Where(home => home.Service == Service.Claude).Select(home => home.Folder), more).Where(home => Directory.Exists(Path.Combine(home, "projects")))
            .GroupBy(home => Real(Path.Combine(home, "projects")), StringComparer.OrdinalIgnoreCase).Select(place => (place.Key, place.ToArray()));

    /// <summary>Who is signed in now in every folder of Claude. Only the address is taken; the keys are in another file, which is not opened.</summary>
    public IEnumerable<(ulong SignIn, string Email)> ClaudeEmails(IEnumerable<Home> homes, IEnumerable<string>? more = null)
    {
        foreach (var home in ClaudeHomes(homes.Where(home => home.Service == Service.Claude).Select(home => home.Folder), more))
            if (EmailOf(home) is { } email) yield return (KeyOf(home), email);
    }

    internal string? EmailOf(string home)
    {
        // Without the variable the settings of the usual folder lie beside it, with it inside.
        var usual = Same(home, Path.Combine(user, ".claude")) && !(Set("CLAUDE_CONFIG_DIR") is { } chosen && Same(chosen, home));
        return EmailIn(Path.Combine(usual ? user : home, ".claude.json"));
    }

    private IEnumerable<string> ClaudeHomes(IEnumerable<string> added, IEnumerable<string>? more)
    {
        var several = Path.Combine(user, ".claude-accounts");
        string[] launched = [];
        try { if (Directory.Exists(several)) launched = Directory.GetDirectories(several); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return new[] { Main(Service.Claude), Path.Combine(user, ".claude") }.Concat(launched).Concat(added).Concat(more ?? [])
            .Where(Path.IsPathFullyQualified).Select(home => Path.TrimEndingDirectorySeparator(Path.GetFullPath(home))).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string Real(string folder)
    {
        try { return Path.TrimEndingDirectorySeparator(new DirectoryInfo(folder).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? folder); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return folder; }
    }
}

/// <summary>
/// Which sign-in of Claude led a session at what time. The common log does not tell it, but every sign-in keeps its own list of what was
/// entered, with the number of the session and the time. The text in that list is passed by.
/// </summary>
public sealed class ClaudeSessions
{
    private readonly Dictionary<string, List<(long At, ulong SignIn)>> entered = [];
    private readonly Dictionary<string, HashSet<ulong>> present = [];

    private readonly string[] homes;
    private bool read;

    public ClaudeSessions(IEnumerable<string> homes) => this.homes = [.. homes];

    /// <summary>Not before somebody asks: while the logs have nothing new, these lists are not needed.</summary>
    private void Read()
    {
        if (read) return;
        read = true;
        foreach (var home in homes)
        {
            var key = SignIns.KeyOf(home);
            try
            {
                var list = Path.Combine(home, "history.jsonl");
                if (File.Exists(list))
                {
                    using var reader = new StreamReader(new FileStream(list, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                    while (reader.ReadLine() is { } line) Entered(line, key);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            foreach (var name in new[] { "session-env", "file-history" })
                try
                {
                    var folder = new DirectoryInfo(Path.Combine(home, name));
                    if (!folder.Exists || folder.LinkTarget != null) continue; // A common folder proves nothing.
                    foreach (var session in folder.EnumerateDirectories())
                        (present.TryGetValue(session.Name, out var owners) ? owners : present[session.Name] = []).Add(key);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        foreach (var marks in entered.Values) marks.Sort();
    }

    private void Entered(string line, ulong key)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var item = document.RootElement;
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("sessionId", out var session) || session.ValueKind != JsonValueKind.String
                || !item.TryGetProperty("timestamp", out var time) || time.ValueKind != JsonValueKind.Number || !time.TryGetInt64(out var at)) return;
            var name = session.GetString()!;
            (entered.TryGetValue(name, out var marks) ? marks : entered[name] = []).Add((at / 1000, key));
        }
        catch (JsonException) { }
    }

    /// <summary>0: nobody has left a trace of this session.</summary>
    public ulong Of(string? session, long at)
    {
        if (session == null) return 0;
        Read();
        if (entered.TryGetValue(session, out var marks))
        {
            var last = marks.FindLastIndex(mark => mark.At <= at);
            return marks[Math.Max(last, 0)].SignIn;
        }
        return present.TryGetValue(session, out var owners) && owners.Count == 1 ? owners.First() : 0;
    }
}
