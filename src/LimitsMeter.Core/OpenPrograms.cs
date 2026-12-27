using System.Collections.Concurrent;

namespace LimitsMeter.Core;

/// <summary>What to do with a program after its answer.</summary>
internal enum After { Keep, Close, AskNew }

/// <summary>
/// Programs that stay open and are asked again and again: almost everything they read, they read at the start.
/// One for each account. A new one is started when the old has fallen or is silent, was updated, or somebody else has signed in.
/// </summary>
/// <param name="wanted">Whether the program of this account may stay open now.</param>
internal sealed class OpenPrograms(Cli cli, Func<(Service Service, string Folder), bool> wanted)
{
    internal sealed class Session(Cli.Conversation talk, string? stamp)
    {
        public Cli.Conversation Talk { get; } = talk;
        public string? Stamp { get; } = stamp;
        public bool Begun { get; set; }
        /// <summary>Told by the program at its start.</summary>
        public string? Account { get; set; }
        public int Number = 1;
    }

    private sealed class Place
    {
        public readonly SemaphoreSlim Gate = new(1, 1);
        public Session? Open;
        public long Asked;
    }

    /// <summary>One that was open before the computer slept may be silent; there has to be time left for a new one.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    /// <summary>Longer than the slowest schedule: this account is not asked any more.</summary>
    private const long Forgotten = 15 * 60 * 1000;
    private readonly ConcurrentDictionary<(Service, string), Place> places = new();

    /// <param name="stamp">Changes with the program and with the sign-in; null when a change could not be seen, and then nothing stays open.</param>
    public async Task<T> Ask<T>((Service, string) key, string path, string arguments, Home? home, string? stamp, TimeSpan wait,
        Func<Session, CancellationToken, Task<(T Answer, After After)>> ask, CancellationToken stop)
    {
        var place = places.GetOrAdd(key, _ => new());
        await place.Gate.WaitAsync(stop);
        try
        {
            place.Asked = Environment.TickCount64;
            if (place.Open is { } old && (old.Stamp != stamp || old.Talk.Gone)) await Close(place);
            while (true)
            {
                var again = place.Open != null;
                var session = place.Open ??= new(cli.Start(path, arguments, home), stamp);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                limit.CancelAfter(again && Patience < wait ? Patience : wait);
                try
                {
                    var (answer, after) = await ask(session, limit.Token);
                    if (after != After.Keep) await Close(place);
                    if (after != After.AskNew || !again) return answer;
                }
                catch (Exception error)
                {
                    await Close(place);
                    if (!again || stop.IsCancellationRequested || !Usage.CliFailure(error)) throw;
                }
            }
        }
        finally
        {
            try { if (place.Open != null && (stamp == null || !wanted(key))) await Close(place); }
            finally { place.Gate.Release(); }
        }
    }

    /// <summary>Closes what may not stay open any more. Does not wait.</summary>
    public void Look()
    {
        foreach (var (key, place) in places)
            if (place.Open != null && Spare(key, place)) _ = Task.Run(() => Leave(place, () => Spare(key, place)));

        bool Spare((Service, string) key, Place place) => !wanted(key) || Environment.TickCount64 - place.Asked > Forgotten;
    }

    /// <summary>Somebody else has the numbers of this account, or it is being removed.</summary>
    public Task Leave((Service, string) key) => places.TryGetValue(key, out var place) && place.Open != null ? Leave(place, () => true) : Task.CompletedTask;

    private static async Task Leave(Place place, Func<bool> spare)
    {
        await place.Gate.WaitAsync();
        try { if (spare()) await Close(place); }
        finally { place.Gate.Release(); }
    }

    private static async Task Close(Place place)
    {
        if (place.Open is not { } old) return;
        place.Open = null;
        await old.Talk.DisposeAsync();
    }
}
