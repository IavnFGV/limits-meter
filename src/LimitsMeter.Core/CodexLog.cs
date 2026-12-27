using System.Text.Json;

namespace LimitsMeter.Core;

/// <summary>
/// What is left of Codex, as it writes itself into the log of a session after every answer of the model. Nobody has to be started for it.
/// Only the end of the logs that are being written now is read, and what has not grown is not read again.
/// </summary>
internal sealed class CodexLog
{
    /// <summary>A record may be followed by a long output of some command.</summary>
    private const int Tail = 256 * 1024;
    private const int Written = 300;
    private readonly Dictionary<string, long> read = [];
    private Reading? last;

    /// <returns>The newest record of all sessions, with its time in Observed; null when there has been none since the start.</returns>
    public Reading? Read(string sessions)
    {
        lock (read)
        {
            try
            {
                var since = DateTime.UtcNow.AddSeconds(-Written);
                foreach (var file in new DirectoryInfo(sessions).EnumerateFiles("*.jsonl", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Where(file => file.LastWriteTimeUtc >= since))
                    Read(file);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return last;
        }
    }

    private void Read(FileInfo file)
    {
        try
        {
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            var (length, from) = (stream.Length, read.GetValueOrDefault(file.FullName));
            if (length == from) return;
            from = Math.Max(from > length ? 0 : from, length - Tail); // Shorter than before: it has been written anew.
            var bytes = new byte[length - from];
            stream.Position = from;
            stream.ReadExactly(bytes);
            var end = bytes.AsSpan().LastIndexOf((byte)'\n') + 1; // The rest is still being written.
            read[file.FullName] = from + end;
            for (var stop = end - 1; stop > 0;)
            {
                var start = bytes.AsSpan(0, stop).LastIndexOf((byte)'\n') + 1;
                if (Take(bytes.AsMemory(start, stop - start))) return;
                stop = start - 1;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private bool Take(ReadOnlyMemory<byte> line)
    {
        if (line.Span.IndexOf("\"token_count\""u8) < 0 || line.Span.IndexOf("\"rate_limits\""u8) < 0) return false;
        try
        {
            using var document = JsonDocument.Parse(line);
            if (Usage.Property(document.RootElement, "payload") is not { } payload || Usage.Identity(payload, "type") != "token_count"
                || Usage.Property(payload, "rate_limits") is not { ValueKind: JsonValueKind.Object } limits
                || Usage.Identity(limits, "limit_id") is { } id && id != "codex" // Some models have a limit of their own.
                || !DateTimeOffset.TryParse(Usage.Identity(document.RootElement, "timestamp"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var time)
                || Usage.FromCodex(limits) is not { State: ReadingState.Ok } row) return false;
            var at = Math.Min(time.ToUnixTimeSeconds(), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (!(last?.Observed >= at)) last = row with { Observed = at };
            return true;
        }
        catch (JsonException) { return false; }
    }
}
