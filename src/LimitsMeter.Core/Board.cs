using System.Globalization;
using System.Text.Json;

namespace LimitsMeter.Core;

/// <summary>
/// The limits that Busy Eyebright has already asked for all programs of this computer: docs/limits.md in its repository.
/// A file that is old, broken or of another format is as good as none, and the widget asks by itself.
/// </summary>
public sealed class Board(string path, Func<long>? clock = null)
{
    /// <summary>
    /// It writes every minute, so after three it is gone. While nobody works it asks once in twelve hours, and its number is still true.
    /// When the widget has a reason to ask, only a recent number will do instead of an answer.
    /// </summary>
    internal const long Alive = 180, Kept = 13 * 3600, Recent = 330;
    private const long Ahead = 60, Largest = 1 << 20;

    private sealed record Row(Service Service, string? Account, string? Group, Reading Reading);
    private sealed record Whole(long Written, IReadOnlyList<Row> Rows);

    private readonly Func<long> clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    private readonly object guard = new();
    private (DateTime, long) stamp;
    private Whole? known;

    /// <summary>LIMITS_METER_BOARD is another folder, for the bench: docs/bench.md.</summary>
    public static string UsualPath => Path.Combine(Environment.GetEnvironmentVariable("LIMITS_METER_BOARD") is { Length: > 0 } other ? Path.GetFullPath(other)
        : Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "", "busy-eyebright"), "limits.json");

    /// <param name="account">The e-mail, only for Claude: of the other services there is only the usual sign-in.</param>
    /// <returns>Null: nothing about this account that can be used now. Observed tells when it was measured.</returns>
    public Reading? Of(Service service, string? account = null, long within = Kept)
    {
        var now = clock();
        if (Read() is not { } whole || !Between(whole.Written, now - Alive, now + Ahead)) return null;
        var rows = whole.Rows.Where(row => row.Service == service && string.Equals(row.Account, account, StringComparison.OrdinalIgnoreCase)
            && Between(row.Reading.Observed!.Value, now - within, now + Ahead)).ToArray();
        var other = service == Service.Antigravity ? rows.FirstOrDefault(row => row.Group == LimitModel.OtherGroup)?.Reading : null;
        return rows.FirstOrDefault(row => row.Group == (service == Service.Antigravity ? LimitModel.OwnGroup : null))?.Reading is { } own
            ? own with { Other = other, Observed = Math.Min(now, own.Observed!.Value) } : null;
    }

    private static bool Between(long value, long from, long to) => value >= from && value <= to;

    /// <summary>What has not changed is not read again.</summary>
    private Whole? Read()
    {
        lock (guard)
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > Largest) return null;
                var now = (file.LastWriteTimeUtc, file.Length);
                if (now == stamp) return known;
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // It may be replaced meanwhile.
                using var document = JsonDocument.Parse(stream);
                (stamp, known) = (now, Parse(document.RootElement));
            }
            catch (JsonException) { (stamp, known) = (default, null); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        return known;
    }

    /// <summary>One value of a wrong kind makes the whole file strange. A service or a window with a new name is only passed by.</summary>
    private static Whole? Parse(JsonElement root)
    {
        try
        {
            if (root.GetProperty("format").GetInt32() != 1) return null;
            var rows = new List<Row>();
            foreach (var item in root.GetProperty("services").EnumerateArray())
            {
                var reading = new Reading(Observed: Time(item.GetProperty("measured_utc")) ?? throw new FormatException(), State: ReadingState.Ok);
                var name = item.GetProperty("service").GetString();
                Service? service = name switch { "codex" => Service.Codex, "claude" => Service.Claude, "antigravity" => Service.Antigravity, _ => null };
                foreach (var window in item.GetProperty("windows").EnumerateArray())
                {
                    var (left, reset) = (window.GetProperty("left_percent").GetDouble(), Time(window.GetProperty("resets_utc")));
                    if (left is not (>= 0 and <= 100)) return null;
                    if (service == Service.Claude) (left, reset) = (Math.Floor(left), Usage.WholeMinute(reset));
                    reading = window.GetProperty("name").GetString() switch
                    {
                        "5h" => reading with { Short = left, ShortReset = reset },
                        "week" => reading with { Weekly = left, WeeklyReset = reset },
                        _ => reading,
                    };
                }
                if (item.TryGetProperty("credits", out var credits) && credits.ValueKind != JsonValueKind.Null && credits.GetDouble() is > 0 and var paid) reading = reading with { Credits = paid };
                if (service is { } known && (reading.Weekly ?? reading.Short) != null) rows.Add(new(known, item.GetProperty("account").GetString(), item.GetProperty("group").GetString(), reading));
            }
            return new(Time(root.GetProperty("written_utc")) ?? throw new FormatException(), rows);
        }
        catch (Exception error) when (error is KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    private static long? Time(JsonElement value) => value.ValueKind == JsonValueKind.Null ? null
        : DateTimeOffset.Parse(value.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUnixTimeSeconds();
}
