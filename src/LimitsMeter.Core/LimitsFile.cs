using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LimitsMeter.Core;

/// <summary>
/// What the widget knows now, for other programs on this computer; Busy Eyebright shows it on its board.
/// There is nothing in it that the widget itself does not show: an account is called by the name the user gave, never by its e-mail.
/// </summary>
public sealed class LimitsFile(string path, Meter meter)
{
    public const int Format = 1;

    private sealed record Window(string Name, double LeftPercent, string? ResetsUtc);

    /// <param name="Main">The sign-in of the program itself, the one that its own logs tell about.</param>
    private sealed record Row(string Service, string? Account, bool Main,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Group, Window[] Windows, string MeasuredUtc);

    private sealed record Whole(int Format, string WrittenUtc, IReadOnlyList<Row> Services);

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private Dictionary<(Service, string, bool), Row> known = [];
    private string? written;

    /// <summary>Writes only what is new, so it may be called at any change; what could not be written is tried again at the next one.</summary>
    /// <returns>False when the file could not be written.</returns>
    public bool Save()
    {
        if (meter.Demo) return true;
        var now = new Dictionary<(Service, string, bool), Row>();
        foreach (var (account, other, limits, grouped) in meter.Seen())
        {
            var key = (account.Service, account.Id, other);
            // A failed poll takes nothing away: the reader sees by the time how old the numbers are.
            var row = limits.Failed ? known.GetValueOrDefault(key) : limits.Now.State == ReadingState.Ok && limits.GoodAt > 0 ? RowOf(account, other, limits, grouped) : null;
            if (row != null) now[key] = row with { Account = NameOf(account) };
        }
        known = now;
        // Just started: the numbers of the last time are better than none.
        if (written == null && now.Count == 0) return true;
        var text = JsonSerializer.Serialize(now.Values, Json);
        if (text == written) return true;
        try
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(new Whole(Format, Utc(meter.Now)!, [.. now.Values]), Json));
            File.Move(path + ".new", path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
        written = text;
        return true;
    }

    /// <summary>What was written the last time, for a widget that has just started. An account is found by its name; two with one name are left out.</summary>
    public IEnumerable<(Account Account, bool Other, Reading Reading)> Load(IReadOnlyList<Account> accounts)
    {
        Whole? whole;
        try { whole = File.Exists(path) ? JsonSerializer.Deserialize<Whole>(File.ReadAllText(path), Json) : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { yield break; }
        if (whole is not { Format: Format, Services: { } rows }) yield break;
        foreach (var row in rows)
        {
            if (row is not { Windows: { } windows } || Time(row.MeasuredUtc) is not { } at) continue;
            var same = accounts.Where(account => account.Service.ToString().Equals(row.Service, StringComparison.OrdinalIgnoreCase) && account.Main == row.Main && NameOf(account) == row.Account).ToArray();
            if (same.Length != 1) continue;
            var (hours, week) = (windows.FirstOrDefault(window => window?.Name == "5h"), windows.FirstOrDefault(window => window?.Name == "week"));
            if (hours?.LeftPercent is < 0 or > 100 || week?.LeftPercent is < 0 or > 100) continue;
            yield return (same[0], row.Group == LimitModel.OtherGroup, new(week?.LeftPercent, Time(week?.ResetsUtc), hours?.LeftPercent, Time(hours?.ResetsUtc), at, ReadingState.Ok));
        }
    }

    private static long? Time(string? text) => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time.ToUnixTimeSeconds() : null;

    private static string? NameOf(Account account) => account.Name != "" ? account.Name : null;

    private static Row? RowOf(Account account, bool other, ServiceLimits limits, bool grouped)
    {
        var windows = new List<Window>();
        if (limits.Now.Short is { } hours) windows.Add(new("5h", Math.Round(hours, 1), Utc(limits.Now.ShortReset)));
        if (limits.Now.Weekly is { } week) windows.Add(new("week", Math.Round(week, 1), Utc(limits.Now.WeeklyReset)));
        return windows.Count == 0 ? null : new(account.Service.ToString().ToLowerInvariant(), NameOf(account), account.Main,
            grouped ? other ? LimitModel.OtherGroup : LimitModel.OwnGroup : null, [.. windows], Utc(limits.GoodAt)!);
    }

    private static string? Utc(long? at) => at is >= 0 and <= 253402300799
        ? DateTimeOffset.FromUnixTimeSeconds(at.Value).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) : null;
}
