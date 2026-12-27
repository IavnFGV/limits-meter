using System.Text.Json;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.Core;

/// <summary>What the files on this computer tell without any question.</summary>
/// <param name="Ages">Seconds since somebody last worked with this account; absent when unknown.</param>
/// <param name="Ready">Numbers that somebody else has written down, with their time in Observed.</param>
public sealed record Sight(IReadOnlyDictionary<(Service Service, string Id), long> Ages, IReadOnlyDictionary<(Service Service, string Id), Reading> Ready);

/// <summary>
/// Finds which accounts are being worked with. Only times of files are looked at, and the ends of two lists:
/// what Codex has written about its limits and which sign-in of Claude leads a session.
/// </summary>
/// <param name="more">Folders of Claude named by the user in the settings.</param>
public sealed class Watcher(string dataFolder, SignIns signIns, Usage usage, Func<IEnumerable<string>> more)
{
    private readonly Dictionary<string, (string? Stamp, string? Email)> emails = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> read = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (long At, string Home)> leads = [];

    /// <param name="accounts">Email tells whose the account is, when that is known.</param>
    public Sight Look(IReadOnlyList<Account> accounts)
    {
        var (ages, ready) = (new Dictionary<(Service, string), long>(), new Dictionary<(Service, string), Reading>());
        var claude = accounts.Any(account => account.Service == Service.Claude)
            ? Claude([.. accounts.Select(account => account.HomeIn(dataFolder)).OfType<Home>()]) : [];
        foreach (var account in accounts)
        {
            var (key, home) = ((account.Service, account.Id), account.HomeIn(dataFolder));
            var folder = home?.Folder ?? signIns.Main(account.Service);
            var age = account.Service switch
            {
                Service.Codex => Activity.Age(Path.Combine(folder, "sessions"), DateTime.UtcNow),
                Service.Antigravity => Activity.Age(Path.Combine(folder, ".gemini", "antigravity-cli", "conversations"), DateTime.UtcNow, "*.db*"),
                _ => claude.Where(item => SignIns.Same(item.Key, folder) || account.Email != null && string.Equals(EmailOf(item.Key), account.Email, StringComparison.OrdinalIgnoreCase))
                    .Select(item => (long?)item.Value).Min(),
            };
            if (age is { } seconds) ages[key] = seconds;
            if (usage.Ready(account.Service, home) is { } row) ready[key] = row;
        }
        return new(ages, ready);
    }

    /// <returns>For every sign-in that leads a session now: how long ago something was written there.</returns>
    private Dictionary<string, long> Claude(IReadOnlyList<Home> homes)
    {
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var (projects, sharing) in signIns.ClaudePlaces(homes, more()))
        {
            FileInfo[] files;
            var now = DateTime.UtcNow;
            try
            {
                files = [.. new DirectoryInfo(projects).EnumerateFiles("*.jsonl", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                    .Where(file => now - file.LastWriteTimeUtc <= TimeSpan.FromSeconds(LimitModel.Fresh))];
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
            if (files.Length > 0 && sharing.Length > 1) foreach (var home in sharing) Read(home);
            foreach (var file in files)
            {
                // project/session.jsonl, or the helpers of a session deeper in project/session.
                var session = Path.GetFileNameWithoutExtension(Path.GetRelativePath(projects, file.FullName).Split(Path.DirectorySeparatorChar).ElementAtOrDefault(1) ?? "");
                var home = sharing.Length == 1 ? sharing[0] : Leads(session, sharing);
                var age = Math.Max(0, (long)(now - file.LastWriteTimeUtc).TotalSeconds);
                if (!result.TryGetValue(home, out var known) || age < known) result[home] = age;
            }
        }
        return result;
    }

    /// <summary>Several sign-ins write into one folder. Without a trace of the session it is taken for the usual one.</summary>
    private string Leads(string session, string[] sharing)
    {
        if (leads.TryGetValue(session, out var lead)) return lead.Home;
        var present = sharing.Where(home => new DirectoryInfo(Path.Combine(home, "session-env")) is { Exists: true, LinkTarget: null } && Directory.Exists(Path.Combine(home, "session-env", session))).ToArray();
        return present.Length == 1 ? present[0] : sharing.FirstOrDefault(home => SignIns.Same(home, signIns.Main(Service.Claude))) ?? sharing[0];
    }

    /// <summary>Every sign-in lists what was entered, with the session and the time. The text is passed by. Only what is new is read.</summary>
    private void Read(string home)
    {
        try
        {
            var file = new FileInfo(Path.Combine(home, "history.jsonl"));
            var from = read.GetValueOrDefault(home);
            if (!file.Exists || file.Length == from) return;
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            if (from > stream.Length) from = 0;
            var bytes = new byte[stream.Length - from];
            stream.Position = from;
            stream.ReadExactly(bytes);
            var (start, all) = (0, bytes.AsMemory());
            while (bytes.AsSpan(start).IndexOf((byte)'\n') is >= 0 and var length)
            {
                Entered(all.Slice(start, length), home);
                start += length + 1;
            }
            read[home] = from + start;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private void Entered(ReadOnlyMemory<byte> line, string home)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            if (Usage.Identity(document.RootElement, "sessionId") is not { } session || Usage.Property(document.RootElement, "timestamp") is not { ValueKind: JsonValueKind.Number } time || !time.TryGetInt64(out var at)) return;
            if (!leads.TryGetValue(session, out var known) || known.At <= at) leads[session] = (at, home);
        }
        catch (JsonException) { }
    }

    /// <summary>The file with the address changes all the time, so it is read again only after a new sign-in.</summary>
    private string? EmailOf(string home)
    {
        var stamp = Usage.VersionOf(Path.Combine(home, ".credentials.json"));
        if (emails.TryGetValue(home, out var known) && known.Stamp == stamp && known.Email != null) return known.Email;
        emails[home] = (stamp, signIns.EmailOf(home));
        return emails[home].Email;
    }
}
