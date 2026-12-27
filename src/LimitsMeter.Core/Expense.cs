using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LimitsMeter.Core;

/// <summary>What was used since the start of the widget: seconds of the processor and bytes.</summary>
public sealed record Used(double Processor, long Read, long Memory, long MostMemory);

/// <summary>One of the two columns of the table: the widget itself or the programs it has started for the questions.</summary>
/// <param name="Share">Average part of one core, 0 to 1.</param>
/// <param name="Traffic">Bytes, an estimate.</param>
public sealed record Bill(double Processor, double Share, long Memory, long MostMemory, long Read, long Traffic);

/// <summary>
/// What the widget costs today. There is no timer here: the counters are kept by Windows and are read only when somebody looks,
/// when a question is asked and at the exit. The file is written at the exit and at most once in five minutes.
/// </summary>
public sealed class Expense
{
    /// <summary>Measured on 27 December 2026 with a proxy that counts bytes, docs/cost.md. Windows does not tell the traffic of a program without the rights of an administrator.</summary>
    private static readonly Dictionary<Service, long> Traffic = new() { [Service.Codex] = 276 * 1024, [Service.Claude] = 28 * 1024, [Service.Antigravity] = 186 * 1024 };
    private const double Often = 300;

    private sealed record Day
    {
        public string Date { get; init; } = "";
        public double Seconds { get; init; }
        public double OwnProcessor { get; init; }
        public long OwnRead { get; init; }
        public long OwnTraffic { get; init; }
        public double Processor { get; init; }
        public long Read { get; init; }
        public Dictionary<string, int> Questions { get; init; } = [];
    }

    private readonly string? path;
    private readonly Func<DateTime> clock;
    private readonly Func<(Used Own, Used Programs)> measure;
    private readonly object guard = new();
    private Day day;
    private (Used Own, Used Programs) last = (new(0, 0, 0, 0), new(0, 0, 0, 0));
    private DateTime at, saved;

    /// <param name="path">Null: nothing is written.</param>
    /// <param name="started">When this process has started, because the counters go from there.</param>
    public Expense(string? path, Func<DateTime>? clock = null, Func<(Used, Used)>? measure = null, DateTime? started = null)
    {
        (this.path, this.clock, this.measure) = (path, clock ?? (() => DateTime.Now), measure ?? Measure);
        saved = this.clock();
        at = started ?? Process.GetCurrentProcess().StartTime;
        day = Load() is { } known && known.Date == Name(at) ? known : new Day { Date = Name(at) };
    }

    private static string Name(DateTime time) => time.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A program is being started to ask about this service.</summary>
    public void Asked(Service service)
    {
        lock (guard)
        {
            Settle();
            var name = Usage.Name(service);
            day.Questions[name] = day.Questions.GetValueOrDefault(name) + 1;
            if (Math.Abs((clock() - saved).TotalSeconds) >= Often) Save();
        }
    }

    /// <summary>The widget itself has read a page of the web.</summary>
    public void Loaded(long bytes)
    {
        lock (guard)
        {
            Settle();
            day = day with { OwnTraffic = day.OwnTraffic + bytes };
        }
    }

    /// <summary>The network of today alone: it is asked at every look, so the counters of Windows are not touched.</summary>
    public long TrafficToday()
    {
        lock (guard) return Name(clock()) == day.Date ? day.OwnTraffic + LimitModel.Services.Sum(service => day.Questions.GetValueOrDefault(Usage.Name(service)) * Traffic[service]) : 0;
    }

    public (Bill Own, Bill Programs, IReadOnlyDictionary<Service, int> Questions) Today()
    {
        lock (guard)
        {
            Settle();
            var asked = LimitModel.Services.ToDictionary(service => service, service => day.Questions.GetValueOrDefault(Usage.Name(service)));
            var time = Math.Max(1, day.Seconds);
            return (new(day.OwnProcessor, day.OwnProcessor / time, last.Own.Memory, last.Own.MostMemory, day.OwnRead, day.OwnTraffic),
                new(day.Processor, day.Processor / time, last.Programs.Memory, last.Programs.MostMemory, day.Read, asked.Sum(item => item.Value * Traffic[item.Key])), asked);
        }
    }

    public void Close()
    {
        lock (guard)
        {
            Settle();
            Save();
        }
    }

    /// <summary>Adds what was used since the last time. Of a night that has passed meanwhile, today gets its part by the time.</summary>
    private void Settle()
    {
        var (now, used) = (clock(), measure());
        var passed = Math.Max(0, (now - at).TotalSeconds);
        var part = 1.0;
        if (Name(now) != day.Date)
        {
            part = passed > 0 ? Math.Clamp(now.TimeOfDay.TotalSeconds / passed, 0, 1) : 1;
            day = new Day { Date = Name(now) };
        }
        day = day with
        {
            Seconds = day.Seconds + passed * part,
            OwnProcessor = day.OwnProcessor + Math.Max(0, used.Own.Processor - last.Own.Processor) * part, OwnRead = day.OwnRead + (long)(Math.Max(0, used.Own.Read - last.Own.Read) * part),
            Processor = day.Processor + Math.Max(0, used.Programs.Processor - last.Programs.Processor) * part, Read = day.Read + (long)(Math.Max(0, used.Programs.Read - last.Programs.Read) * part),
        };
        (last, at) = (used, now);
    }

    private static (Used, Used) Measure()
    {
        using var own = Process.GetCurrentProcess();
        var read = GetProcessIoCounters(own.Handle, out var counters) ? (long)counters.ReadBytes : 0;
        var programs = Job.Used();
        return (new(own.TotalProcessorTime.TotalSeconds, read, own.PrivateMemorySize64, own.PeakPagedMemorySize64), new(programs.Processor, programs.Read, programs.Memory, programs.MostMemory));
    }

    private Day? Load()
    {
        try { return path != null && File.Exists(path) ? JsonSerializer.Deserialize<Day>(File.ReadAllText(path)) is { Questions: not null } known ? known : null : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private void Save()
    {
        saved = clock();
        if (path == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(day));
            File.Move(path + ".new", path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // The numbers of a day are not worth a message.
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Counters { public ulong Reads, Writes, Others, ReadBytes, WrittenBytes, OtherBytes; }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessIoCounters(IntPtr process, out Counters counters);
}
