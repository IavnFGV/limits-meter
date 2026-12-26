using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace AppSupport;

/// <summary>
/// What ended the program. An unhandled error is written to the journal by the program itself; what it could not write
/// (it was killed, it hung, it did not get as far as its own code) is taken from the journal of Windows when a report is made.
/// The text of an exception may hold the user's content, so only its kind, its code and the places in the code are kept.
/// </summary>
public static partial class Crash
{
    public const string Operation = "crash", Argument = "--rescue";
    private const int Days = 14, Most = 20;
    private const string Clr = ".NET Runtime", Fault = "Application Error", Hang = "Application Hang";

    /// <summary>Call before anything else in the program. The error itself still ends it.</summary>
    /// <param name="then">For example starts the program again, only to update it or to write to the developer.</param>
    public static void Watch(Journal journal, Action? then = null)
    {
        var told = 0;
        AppDomain.CurrentDomain.UnhandledException += (_, crash) =>
        {
            if (crash.ExceptionObject is Exception error) journal.Add(new JournalEvent($"crash:{Guid.NewGuid()}", "failed", Operation, Describe(error)));
            if (Interlocked.Exchange(ref told, 1) == 0) then?.Invoke();
        };
    }

    /// <summary>Starts this program again with Argument. This process is about to end, so another one talks to the user.</summary>
    public static void Restart()
    {
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, Argument) { UseShellExecute = false })?.Dispose(); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { }
    }

    /// <summary>The kind of the first cause, the first place that is not of .NET, and all places without file names.</summary>
    public static EventError Describe(Exception error)
    {
        var trace = new StringBuilder();
        string? place = null;
        for (var one = error; one != null; one = one.InnerException)
        {
            trace.Append(CultureInfo.InvariantCulture, $"{one.GetType().FullName} (0x{one.HResult:X8})\n");
            var frames = Frames(one.StackTrace);
            foreach (var frame in frames) trace.Append("   at ").Append(frame).Append('\n');
            place = Own(frames) ?? place; // The deepest cause wins.
        }
        return new EventError(error.GetBaseException().GetType().Name, place, trace.ToString());
    }

    private static string[] Frames(string? trace) => [.. FramePattern().Matches(trace ?? "").Select(match => match.Groups[1].Value)];

    private static string? Own(IEnumerable<string> frames) =>
        frames.FirstOrDefault(frame => !frame.StartsWith("System.", StringComparison.Ordinal) && !frame.StartsWith("Microsoft.", StringComparison.Ordinal) && !frame.StartsWith("MS.", StringComparison.Ordinal))?.Split('(')[0];

    /// <summary>What Windows knows about the last failures of this program. Empty when it cannot be asked.</summary>
    internal static IReadOnlyList<JournalEvent> FromWindows(string exe)
    {
        if (!OperatingSystem.IsWindows()) return [];
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wevtutil.exe"))
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.Unicode };
            var query = $"*[System[Provider[@Name='{Clr}' or @Name='{Fault}' or @Name='{Hang}'] and (Level=1 or Level=2) and TimeCreated[timediff(@SystemTime) <= {Days * 86_400_000L}]]]";
            foreach (var word in new[] { "qe", "Application", "/f:xml", "/rd:true", "/c:300", "/uni:true", $"/q:{query}" }) start.ArgumentList.Add(word);
            using var process = Process.Start(start);
            if (process == null) return [];
            var output = process.StandardOutput.ReadToEndAsync();
            if (!output.Wait(TimeSpan.FromSeconds(5))) // The window waits for this.
            {
                process.Kill();
                return [];
            }
            return Parse(output.Result, exe);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or AggregateException or XmlException) { return []; }
    }

    /// <param name="xml">Events one after another, the newest first, without a common root.</param>
    internal static IReadOnlyList<JournalEvent> Parse(string xml, string exe)
    {
        using var reader = XmlReader.Create(new StringReader($"<all>{xml.Trim('\uFEFF', '\0', ' ', '\r', '\n')}</all>"), new XmlReaderSettings { CheckCharacters = false });
        var found = new List<JournalEvent>();
        foreach (var item in XElement.Load(reader).Elements())
        {
            if (Read(item, exe) is { } one) found.Add(one);
            if (found.Count == Most) break;
        }
        found.Reverse();
        return found;
    }

    private static JournalEvent? Read(XElement item, string exe)
    {
        var space = item.Name.Namespace;
        var system = item.Element(space + "System");
        var (source, number) = (system?.Element(space + "Provider")?.Attribute("Name")?.Value, system?.Element(space + "EventID")?.Value);
        if (!DateTimeOffset.TryParse(system?.Element(space + "TimeCreated")?.Attribute("SystemTime")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)) return null;
        var data = item.Element(space + "EventData")?.Elements(space + "Data").ToArray() ?? [];
        string? Named(string name) => data.FirstOrDefault(one => one.Attribute("Name")?.Value == name)?.Value;
        EventError error;
        if (source == Clr)
        {
            var text = data.FirstOrDefault()?.Value ?? "";
            if (!text.Contains($"Application: {exe}", StringComparison.OrdinalIgnoreCase)) return null;
            var frames = Frames(text);
            var kinds = KindPattern().Matches(text).Select(match => match.Groups[1].Value).ToArray();
            error = new EventError(kinds.LastOrDefault()?.Split('.')[^1] ?? $"DotNet{number}", Own(frames), string.Concat(kinds.Select(kind => kind + "\n")) + string.Concat(frames.Select(frame => $"   at {frame}\n")));
        }
        else
        {
            if (!string.Equals(Named("AppName") ?? data.FirstOrDefault()?.Value, exe, StringComparison.OrdinalIgnoreCase)) return null;
            var code = Named("ExceptionCode") ?? data.ElementAtOrDefault(6)?.Value;
            if (source == Fault && code?.EndsWith("e0434352", StringComparison.OrdinalIgnoreCase) == true) return null; // An error of .NET, and .NET has told more about it.
            error = source == Hang ? new EventError("NotResponding", null, null)
                : new EventError($"Windows 0x{code}", $"{Named("ModuleName") ?? data.ElementAtOrDefault(3)?.Value}+{Named("FaultingOffset") ?? data.ElementAtOrDefault(7)?.Value}", null);
        }
        return new JournalEvent($"windows:{system!.Element(space + "EventRecordID")?.Value}:{time.UtcTicks}", "failed", Operation, error,
            Attributes: new() { ["source"] = JsonSerializer.SerializeToElement(source), ["windows_event"] = JsonSerializer.SerializeToElement(number) }) { TimeUtc = time };
    }

    /// <summary>Lines of the journal and what Windows adds to them. A failure that both have seen is told once, by the program.</summary>
    internal static string Join(string journal, IEnumerable<JournalEvent> windows)
    {
        var own = new List<DateTimeOffset>();
        foreach (var line in journal.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            using var item = JsonDocument.Parse(line);
            if (item.RootElement.TryGetProperty("operation", out var operation) && operation.ValueEquals(Operation)
                && item.RootElement.TryGetProperty("time_utc", out var at) && at.TryGetDateTimeOffset(out var time)) own.Add(time);
        }
        return journal + string.Concat(windows.Where(item => !own.Any(time => (item.TimeUtc - time).Duration() < TimeSpan.FromSeconds(30)))
            .Select(item => JsonSerializer.Serialize(item, Journal.Json) + "\n"));
    }

    [GeneratedRegex(@"^[ \t]+at (.+?)(?: in .+?:line \d+)?\r?$", RegexOptions.Multiline)]
    private static partial Regex FramePattern();

    [GeneratedRegex(@"(?:Exception Info: |---> )([A-Za-z_][\w.+`]*)")]
    private static partial Regex KindPattern();
}
