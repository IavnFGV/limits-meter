using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LimitsMeter.Core.Costs;

/// <summary>Where one sign-in of a program keeps its logs.</summary>
public sealed record LogFolder(Service Service, string Path)
{
    /// <param name="home">Null is the usual sign-in of the program.</param>
    public static IEnumerable<LogFolder> Of(Service service, Home? home)
    {
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        switch (service)
        {
            case Service.Codex:
                var codex = home?.Folder ?? Environment.GetEnvironmentVariable("CODEX_HOME") ?? System.IO.Path.Combine(user, ".codex");
                yield return new(service, System.IO.Path.Combine(codex, "sessions"));
                yield return new(service, System.IO.Path.Combine(codex, "archived_sessions"));
                break;
            case Service.Claude:
                yield return new(service, System.IO.Path.Combine(home?.Folder ?? Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? System.IO.Path.Combine(user, ".claude"), "projects"));
                break;
            default:
                yield return new(service, System.IO.Path.Combine(home?.Folder ?? user, ".gemini", "antigravity-cli", "conversations"));
                break;
        }
    }
}

/// <summary>How far a log has been read. For a database Place is the time of its last change.</summary>
/// <param name="Model">The model that was at work there: Codex names it apart from the counters.</param>
public readonly record struct LogState(long Place, string Model);

/// <summary>Takes counters of tokens out of the logs. What was said in the conversations is passed by.</summary>
public static class LogReader
{
    public static ulong Key(string text) => BitConverter.ToUInt64(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    internal static void Read(LogFolder folder, IReadOnlyDictionary<ulong, LogState> before, Dictionary<ulong, LogState> after, Action<ulong, Spent> add, CancellationToken stop)
    {
        var database = folder.Service == Service.Antigravity;
        FileInfo[] files;
        try
        {
            files = new DirectoryInfo(folder.Path).GetFiles(database ? "*.db" : "*.jsonl", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return; }
        foreach (var file in files)
        {
            stop.ThrowIfCancellationRequested();
            var name = Key(file.FullName.ToLowerInvariant()); // Folders are named after projects, so the name itself is not kept.
            var state = before.TryGetValue(name, out var known) ? known : new(0, "");
            try
            {
                if (database)
                {
                    var log = new FileInfo(file.FullName + "-wal"); // Fresh records are there first.
                    var changed = Math.Max(file.LastWriteTimeUtc.Ticks, log.Exists ? log.LastWriteTimeUtc.Ticks : 0);
                    if (changed != state.Place && Antigravity(file, add)) state = new(changed, "");
                }
                else state = Lines(file, folder.Service, state, add, stop);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            after[name] = state;
        }
    }

    private static LogState Lines(FileInfo file, Service service, LogState state, Action<ulong, Spent> add, CancellationToken stop)
    {
        if (file.Length == state.Place) return state;
        using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
        var (place, model) = state.Place > stream.Length ? (0, "") : (state.Place, state.Model); // It has been written anew.
        stream.Position = place;
        var (buffer, held) = (new byte[1 << 18], 0);
        while (true)
        {
            stop.ThrowIfCancellationRequested();
            if (held == buffer.Length) Array.Resize(ref buffer, buffer.Length * 2);
            var got = stream.Read(buffer, held, buffer.Length - held);
            if (got == 0) return new(place, model); // A line without its end is still being written.
            var (start, seek) = (0, held);
            held += got;
            while (buffer.AsSpan(seek, held - seek).IndexOf((byte)'\n') is >= 0 and var end)
            {
                Line(buffer.AsMemory(start, seek + end - start));
                start = seek = seek + end + 1;
            }
            place += start;
            held -= start;
            Buffer.BlockCopy(buffer, start, buffer, 0, held);
        }

        void Line(ReadOnlyMemory<byte> line)
        {
            var text = line.Span;
            if (service == Service.Claude ? text.IndexOf("\"usage\""u8) < 0 || text.IndexOf("\"assistant\""u8) < 0
                : text.IndexOf("\"token_count\""u8) < 0 && text.IndexOf("\"turn_context\""u8) < 0) return;
            try
            {
                using var document = JsonDocument.Parse(line);
                if (service == Service.Claude) Claude(document.RootElement, add);
                else Codex(document.RootElement, ref model, add);
            }
            catch (JsonException) { }
        }
    }

    private static void Claude(JsonElement line, Action<ulong, Spent> add)
    {
        if (Text(line, "type") != "assistant" || Item(line, "message") is not { } message || Item(message, "usage") is not { } usage || Time(line) is not { } at) return;
        var kinds = Item(usage, "cache_creation");
        var (write, hour) = kinds is { } parts ? (Count(parts, "ephemeral_5m_input_tokens"), Count(parts, "ephemeral_1h_input_tokens")) : (Count(usage, "cache_creation_input_tokens"), 0);
        // A resumed session copies the old lines into its own file, with the same names.
        var name = (Text(message, "id") ?? Text(line, "uuid")) + "|" + Text(line, "requestId");
        add(Key(name), new(Service.Claude, at, Model(Text(message, "model")), Count(usage, "input_tokens"), write, hour, Count(usage, "cache_read_input_tokens"),
            Count(usage, "output_tokens"), Text(usage, "speed") == "fast"));
    }

    private static void Codex(JsonElement line, ref string model, Action<ulong, Spent> add)
    {
        if (Item(line, "payload") is not { } payload) return;
        if (Text(line, "type") == "turn_context") { model = Model(Text(payload, "model")); return; }
        if (Text(payload, "type") != "token_count" || Item(payload, "info") is not { } info || Time(line) is not { } at
            || Item(info, "last_token_usage") is not { } last || Item(info, "total_token_usage") is not { } total) return;
        var (read, write) = (Count(last, "cached_input_tokens"), Count(last, "cache_write_input_tokens"));
        // The same counters are often written twice, and a branched session copies them.
        add(Key(total.GetRawText() + last.GetRawText()), new(Service.Codex, at, model, Math.Max(0, Count(last, "input_tokens") - read - write), write, 0, read, Count(last, "output_tokens")));
    }

    private static JsonElement? Item(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;
    private static string? Text(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static long Count(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var count) ? Math.Max(0, count) : 0;
    private static long? Time(JsonElement line) =>
        DateTimeOffset.TryParse(Text(line, "timestamp"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var time) ? time.ToUnixTimeSeconds() : null;

    /// <summary>It goes into a file with commas.</summary>
    private static string Model(string? name) =>
        name is { Length: > 0 and <= 80 } && name.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '.' or '_' or '/' or ':' or '<' or '>') ? name : "?";

    // ------------------------------------------------------------------ Antigravity
    /// <summary>Its database is not described anywhere: the places of the counters were found by a request with known numbers.</summary>
    private static bool Antigravity(FileInfo file, Action<ulong, Spent> add)
    {
        using var data = Sqlite.Open(file.FullName);
        if (data == null) return false;
        // The time is with the steps, the model with the generations. The same counters bring them together.
        var times = new Dictionary<(long, long, long), long>();
        var good = data.Each("select metadata from steps where metadata is not null", 1, row =>
        {
            if (Proto.Bytes(row.Blob(0), 9) is { Length: > 0 } usage && Proto.Number(Proto.Bytes(row.Blob(0), 1), 1) is > 0 and var at) times[Counters(usage)] = at;
        });
        var name = Path.GetFileNameWithoutExtension(file.Name);
        var changed = new DateTimeOffset(file.LastWriteTimeUtc).ToUnixTimeSeconds();
        return good & data.Each("select data, idx from gen_metadata where data is not null", 2, row =>
        {
            var call = Proto.Bytes(row.Blob(0), 1);
            var usage = Proto.Bytes(call, 4);
            if (usage.Length == 0) return;
            var (input, read, output) = Counters(usage);
            add(Key($"{name}|{row.Number(1)}"), new(Service.Antigravity, times.GetValueOrDefault((input, read, output), changed),
                Model(Encoding.UTF8.GetString(Proto.Bytes(call, 19))), input, 0, 0, read, output));
        });

        static (long Input, long Read, long Output) Counters(ReadOnlySpan<byte> usage) => (Proto.Number(usage, 2), Proto.Number(usage, 5), Proto.Number(usage, 3));
    }
}
