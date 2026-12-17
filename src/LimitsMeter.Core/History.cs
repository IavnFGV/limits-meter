using System.Globalization;

namespace LimitsMeter.Core;

/// <summary>
/// Numbers of the last month, kept only on this computer. From them comes the part of the week that one full
/// 5-hour quota costs: the services do not tell it.
/// </summary>
public sealed class History
{
    private const long Kept = 30 * 86400;
    /// <summary>Whole percents are coarse: before this much is used, the answer would be a guess.</summary>
    private const double EnoughShort = 50, EnoughWeekly = 8;
    private readonly string? path;
    private readonly Reading?[] last = new Reading?[2];
    private readonly double[] weekly = new double[2], shorter = new double[2];

    /// <param name="path">Null: nothing is written.</param>
    public History(string? path, long now)
    {
        this.path = path;
        if (path == null) return;
        try
        {
            if (!File.Exists(path)) return;
            var lines = File.ReadAllLines(path);
            var kept = new List<string>();
            foreach (var line in lines)
            {
                if (Parse(line) is not var (at, service, row) || at < now - Kept || at > now + 86400) continue;
                kept.Add(line);
                Count(service, row);
            }
            if (kept.Count == lines.Length) return;
            File.WriteAllLines(path + ".new", kept);
            File.Move(path + ".new", path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Part of the week that one full 5-hour quota costs, or null while too little has been used.</summary>
    public double? Share(Service service) =>
        shorter[(int)service] >= EnoughShort && weekly[(int)service] >= EnoughWeekly
            ? Math.Clamp(weekly[(int)service] / shorter[(int)service], .02, 1) : null;

    public void Add(Service service, Reading row, long now)
    {
        if (row.Weekly == null || row.Short == null) return;
        if (last[(int)service] is { } before && (before.Weekly, before.Short) == (row.Weekly, row.Short)
            && !Later(before.WeeklyReset, row.WeeklyReset) && !Later(before.ShortReset, row.ShortReset)) return;
        Count(service, row);
        if (path == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, string.Create(CultureInfo.InvariantCulture,
                $"{now},{service},{row.Weekly},{row.WeeklyReset},{row.Short},{row.ShortReset}\n"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // The widget works without it.
    }

    private void Count(Service service, Reading row)
    {
        var i = (int)service;
        var before = last[i];
        last[i] = row;
        // Only inside the same two windows. With the 5-hour quota at zero the week is spent by something else.
        if (before is not { Weekly: { } week, Short: > 0 and { } hours } || row.Weekly > week || row.Short > hours
            || Later(before.WeeklyReset, row.WeeklyReset) || Later(before.ShortReset, row.ShortReset)) return;
        weekly[i] += week - row.Weekly!.Value;
        shorter[i] += hours - row.Short!.Value;
    }

    private static bool Later(long? before, long? after) => after > before + LimitModel.Jitter;

    private static (long At, Service Service, Reading Row)? Parse(string line)
    {
        var parts = line.Split(',');
        if (parts.Length != 6 || !long.TryParse(parts[0], out var at) || !Enum.TryParse<Service>(parts[1], out var service)
            || !Enum.IsDefined(service) || Percent(parts[2]) is not { } week || Percent(parts[4]) is not { } hours) return null;
        return (at, service, new Reading(week, Time(parts[3]), hours, Time(parts[5]), State: ReadingState.Ok));

        static double? Percent(string text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value is >= 0 and <= 100 ? value : null;
        static long? Time(string text) => long.TryParse(text, out var value) ? value : null;
    }
}
