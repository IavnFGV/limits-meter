using System.Collections.Concurrent;
using System.Diagnostics;

namespace LimitsMeter.Core;

/// <summary>How one question to another program or to the network has ended. Never what was asked or answered.</summary>
/// <param name="Ms">Null: it goes on for more than a second and has not ended yet.</param>
/// <param name="Result">One of a few words, or a number of a version.</param>
/// <param name="Error">Kind of the failure.</param>
/// <param name="Added">Asked for an account besides the main one.</param>
public sealed record Call(string Name, long? Ms, string? Result = null, bool Good = true, string? Error = null, bool Added = false);

/// <summary>Watches such questions and tells about them, so that a failure can be repeated with the same answers at the same speed.</summary>
public sealed class Calls(Action<Call>? tell, Func<TimeSpan>? clock = null)
{
    public static readonly Calls Nobody = new(null);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(1), SlowAgain = TimeSpan.FromHours(1);
    private readonly long started = Stopwatch.GetTimestamp();
    private readonly ConcurrentDictionary<(string, string), Known> known = new();
    private sealed record Known(string Result, long Ms, TimeSpan? Slow = null);

    /// <param name="judge">Names the answer: a word, whether it is good, and the kind of the failure.</param>
    /// <param name="often">Asked by a timer: told only when the answer has changed or became much slower.</param>
    /// <param name="who">Tells accounts of one service apart here; it is not passed on.</param>
    public async Task<T> Follow<T>(string name, Func<Task<T>> ask, Func<T, (string Result, bool Good, string? Error)> judge, bool often = false, string who = "")
    {
        if (tell == null) return await ask();
        var watch = Stopwatch.StartNew();
        var added = who != "";
        var before = often ? known.GetValueOrDefault((name, who)) : null;
        try
        {
            var asked = ask();
            // Otherwise nobody would know what was going on when the program ended.
            if (before == null && await Task.WhenAny(asked, Task.Delay(Long)) != asked) tell(new(name, null, Added: added));
            var answer = await asked;
            var (result, good, error) = judge(answer);
            Tell(result, good, error);
            return answer;
        }
        catch (OperationCanceledException)
        {
            Tell("Cancelled", true, null);
            throw;
        }
        catch (Exception error)
        {
            Tell("Failed", false, error.GetType().Name);
            throw;
        }

        void Tell(string result, bool good, string? error)
        {
            var ms = watch.ElapsedMilliseconds;
            var now = clock?.Invoke() ?? Stopwatch.GetElapsedTime(started);
            var same = before?.Result == result + error;
            var slower = same && ms > 2 * before!.Ms && ms - before.Ms >= 1000 && (before.Slow is not { } last || now - last >= SlowAgain);
            // The usual speed is remembered: an answer that is quick again makes the next slow one worth telling.
            if (often) known[(name, who)] = new(result + error, same && !slower ? Math.Min(before!.Ms, ms) : ms, slower ? now : before?.Slow);
            if (!same || slower) tell(new(name, ms, result, good, error, added));
        }
    }
}
