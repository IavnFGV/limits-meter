namespace LimitsMeter.Core;

public enum Service { Codex, Claude, Antigravity }

/// <summary>Why there are numbers or not. Stranger: another account has answered than the one the name was given to.</summary>
public enum ReadingState { Ok, Missing, SignIn, Old, Error, Stranger }

/// <summary>What one service has answered: percent left and time of the reset, in seconds since 1970.</summary>
/// <param name="Account">Identity of the logged-in account the limits belong to, or null when unknown.</param>
public sealed record Reading(double? Weekly = null, long? WeeklyReset = null, double? Short = null, long? ShortReset = null,
    long? Observed = null, ReadingState State = ReadingState.Error, string? Account = null)
{
    /// <summary>Antigravity counts the models of other companies apart from its own: with a week and 5 hours of their own.</summary>
    public Reading? Other { get; init; }
    /// <summary>Paid credits left, only Codex has them.</summary>
    public double? Credits { get; init; }
    /// <summary>Measured by another program, at the time of Observed.</summary>
    public bool Shared { get; init; }
}

public sealed record LimitAlert(Service Service, bool Weekly, double Value, bool Other = false);

/// <summary>What is known about one service.</summary>
public sealed class ServiceLimits
{
    internal sealed class Window
    {
        public readonly List<(long At, double Value)> Samples = [];
        public bool Low;
        /// <summary>The last known value, also when an answer is missing after it.</summary>
        public double? Last;
        public long? LowReset;
    }

    internal readonly Window WeeklyWindow = new(), ShortWindow = new();
    internal Reading? Previous;
    internal string? LastAccount;
    internal bool HasAccountReading;
    internal long GoodAt;
    internal bool Failed;
    /// <summary>After how many seconds a number is old even if no poll has failed: longer than the slowest schedule of the service.</summary>
    internal long OldAfter = 720;

    /// <summary>Empty until the first answer, and that is not an error.</summary>
    public Reading Now { get; internal set; } = new(State: ReadingState.Ok);
    /// <summary>Short value before a confirmed refill, only right after it.</summary>
    public double? RefilledFrom { get; internal set; }
    /// <summary>What has come back with the last answer, and how much was left before.</summary>
    public IReadOnlyList<(bool Weekly, double From, double Left)> Recharged => recharged;
    internal readonly List<(bool Weekly, double From, double Left)> recharged = [];
    /// <summary>The weekly quota is used up.</summary>
    public bool Blocked { get; internal set; }
    /// <summary>At least one of the two vessels is not empty.</summary>
    public bool HasWater => !Blocked && (Now.Short > 0 || Now.Weekly > 0);
    internal double Measured;
    /// <summary>How many percent the last poll has shown as spent, in both windows together.</summary>
    internal double Dropped;
    internal long? ActiveUntil, DroppedAt;

    public bool Working(long now) => ActiveUntil is { } until && now <= until;

    /// <summary>Seconds since the last good answer when later polls have failed or brought nothing new; null while that is not worth telling.</summary>
    public long? Age(long now) => Now.State == ReadingState.Ok && GoodAt > 0 && now - GoodAt >= (Failed ? 120 : OldAfter) ? now - GoodAt : null;

    /// <summary>When the week runs out at the average speed since its beginning; null when it lasts until the reset or it is too early to tell.</summary>
    public long? WeekEnds(long now) => Average(Now.Weekly, Now.WeeklyReset, now, LimitModel.Week, 12 * 3600, 3600);

    /// <summary>The same for the 5-hour quota, only during work: by the last minutes if they show enough, else by the average.</summary>
    public long? ShortEnds(long now)
    {
        if (Pace(now) == null || Now.Short is not { } left || Now.ShortReset is not { } reset) return null;
        var samples = ShortWindow.Samples;
        if (samples.Count < 2 || samples[0].Value - left < 4) return Average(left, reset, now, LimitModel.FiveHours, 1800, 600);
        var seconds = Math.Max(LimitModel.Shortest, samples[^1].At - samples[0].At);
        return Before(now + left * seconds / (samples[0].Value - left), reset, 600);
    }

    private static long? Average(double? value, long? reset, long now, long length, long least, long margin)
    {
        if (value is not { } left || reset is not { } at || left > 95) return null;
        var passed = now - (at - length);
        return passed < least || at <= now ? null : Before(now + left * passed / (100 - left), at, margin);
    }

    private static long? Before(double end, long reset, long margin) => end < reset - margin ? (long)end : null;

    /// <summary>Percent per minute, or null when nothing is being spent now.</summary>
    public double? Pace(long now) =>
        Blocked || !(Working(now) || DroppedAt is { } at && now - at <= LimitModel.Fresh) ? null : Measured;
}

/// <summary>Everything known about one account of one service. Antigravity has two groups of limits, the others only the first one.</summary>
public sealed class AccountLimits
{
    private readonly ServiceLimits own = new(), others = new();
    public ServiceLimits GroupOf(bool other) => other ? others : own;
    /// <summary>The program has told about both groups.</summary>
    public bool Grouped { get; internal set; }
    /// <summary>The models of other companies were spent last, not its own.</summary>
    public bool OthersWork { get; private set; }
    /// <summary>Where there is room for one group only, it is the second one.</summary>
    public bool Turned => Grouped && OthersWork;
    public ServiceLimits Shown => GroupOf(Turned);

    /// <summary>The files of the program do not tell which model works, so its work belongs to the group that was spent last.</summary>
    internal void Turn(bool other)
    {
        if (OthersWork == other) return;
        var (was, now) = (GroupOf(OthersWork), GroupOf(other));
        (now.ActiveUntil, was.ActiveUntil, OthersWork) = (was.ActiveUntil, null, other);
    }
}

/// <summary>
/// Turns answers of the services into pace, alerts and the time of the next poll.
/// The services report whole percents, so two polls in a row are usually equal even during hard work:
/// the pace is measured over the last 15 minutes.
/// </summary>
public sealed class LimitModel
{
    internal const long Fresh = 180;
    /// <summary>The boiler is drawn lower than its number only when the difference can be seen.</summary>
    public const double Visible = 3;
    internal const long Shortest = 180;
    /// <summary>Every start of codex reads about 20 MB, and while it rests its limits change only with a reset.</summary>
    internal const long CodexRest = 3 * 3600;
    private const long Span = 900, Trusted = 1800;
    /// <summary>The same reset is reported a little differently each time; a real one moves by hours.</summary>
    internal const long Jitter = 600;
    internal const double LowLevel = 10;
    private const double Risen = 5;
    private static readonly int[] Schedule = [60, 120, 300, 600];
    private readonly (int Tier, int Quiet)[] pace = new (int, int)[3];

    /// <summary>Each service has a schedule of its own: work in one is no reason to ask the others every minute.</summary>
    public int IntervalOf(Service service) => Schedule[pace[(int)service].Tier];

    public static IReadOnlyList<Service> Services { get; } = [Service.Codex, Service.Claude, Service.Antigravity];
    /// <summary>The names of the two groups of Antigravity. The second one also marks its records in the history.</summary>
    public const string OwnGroup = "Gemini", OtherGroup = "Claude + GPT";
    private readonly AccountLimits[] limits = [new(), new(), new()];
    /// <summary>For Antigravity: of the group that is being spent.</summary>
    public ServiceLimits this[Service service] => limits[(int)service].Shown;
    /// <summary>The account that is on the card.</summary>
    public AccountLimits Of(Service service) => limits[(int)service];
    /// <summary>Another account comes to the card with everything that is known about it.</summary>
    internal void Put(Service service, AccountLimits account)
    {
        limits[(int)service] = account;
        account.GroupOf(false).RefilledFrom = account.GroupOf(true).RefilledFrom = null; // It was filled while nobody looked.
    }
    private AccountLimits Antigravity => limits[(int)Service.Antigravity];
    public ServiceLimits GroupOf(bool other) => Antigravity.GroupOf(other);
    public bool Grouped => Antigravity.Grouped;
    public bool OthersWork => Antigravity.OthersWork;
    public bool Turned => Antigravity.Turned;
    internal void Turn(bool other) => Antigravity.Turn(other);

    /// <param name="ages">Seconds since each program last wrote to its session files; absent when unknown.</param>
    /// <returns>Some program has just started working.</returns>
    public bool Activity(IReadOnlyDictionary<Service, long> ages, long now)
    {
        var started = false;
        foreach (var service in Services)
        {
            var item = service == Service.Antigravity ? GroupOf(OthersWork) : this[service];
            var working = ages.TryGetValue(service, out var age) && age <= Fresh;
            if (working && !item.Working(now))
            {
                started = true;
                pace[(int)service] = (0, 0);
            }
            item.ActiveUntil = working ? now + Fresh - age : null;
        }
        return started;
    }

    /// <summary>Takes the answers of one poll. Returns the shortest time in seconds until one of them is asked again.</summary>
    /// <param name="skip">Was not asked this time, which is not a failure.</param>
    public (int Interval, List<LimitAlert> Alerts) Accept(IReadOnlyDictionary<Service, Reading>? answers, long now, IReadOnlyCollection<Service>? skip = null)
    {
        var alerts = new List<LimitAlert>();
        var interval = Schedule[^1];
        foreach (var service in Services)
        {
            if (skip?.Contains(service) == true) continue;
            ref var its = ref pace[(int)service];
            if (Accept(limits[(int)service], service, answers?.GetValueOrDefault(service) ?? new Reading(), now, alerts)) its = (0, 0);
            else its = its.Quiet == 0 ? (its.Tier, 1) : (Math.Min(Schedule.Length - 1, its.Tier + 1), 0);
            interval = Math.Min(interval, IntervalOf(service));
        }
        return (interval, alerts);
    }

    /// <summary>Takes one answer for one account. True when it is being spent.</summary>
    internal static bool Accept(AccountLimits account, Service service, Reading answer, long now, List<LimitAlert> alerts)
    {
        var activity = false;
        foreach (var other in service == Service.Antigravity ? new[] { false, true } : [false])
        {
            var (item, row) = (account.GroupOf(other), Clean(answer));
            if (other && row.State == ReadingState.Ok)
            {
                account.Grouped = row.Other != null;
                row = Clean(row.Other ?? new Reading()) with
                {
                    State = ReadingState.Ok, Observed = row.Observed, Account = row.Account == null ? OtherGroup : $"{row.Account} · {OtherGroup}",
                };
            }
            if (service == Service.Codex) item.OldAfter = CodexRest + 120;
            item.Dropped = 0;
            item.recharged.Clear();
            var before = item.Previous;
            if (before?.Observed > row.Observed) row = new Reading(); // Never back to an older answer.
            item.RefilledFrom = null;
            item.Failed = row.State == ReadingState.Error;
            if (row is { State: ReadingState.Ok, Observed: { } seen } && seen == before?.Observed)
            {
                // The same measurement once more tells nothing about the pace.
                (item.Now, item.Blocked) = (row, row.Weekly == 0);
                if (item.Working(now)) activity = true;
                continue;
            }
            var at = Math.Min(now, row.Observed ?? now);
            if (item.Failed && item.Now.State == ReadingState.Ok && item.GoodAt > 0 && now - item.GoodAt <= Trusted)
            {
                Keep(item, now);
                if (item.Working(now)) activity = true;
                continue;
            }
            if (!item.Failed) item.GoodAt = at;
            if (row.State == ReadingState.Ok)
            {
                if (item.HasAccountReading && row.Account != item.LastAccount)
                {
                    before = null;
                    item.DroppedAt = null;
                    foreach (var window in new[] { item.WeeklyWindow, item.ShortWindow })
                    {
                        window.Samples.Clear();
                        window.Low = false;
                        window.LowReset = null;
                        window.Last = null;
                    }
                }
                (item.HasAccountReading, item.LastAccount) = (true, row.Account);
            }
            item.Now = row;
            var weekly = Take(item, service, other, before, row, weekly: true, at, alerts, ref activity);
            var shorter = Take(item, service, other, before, row, weekly: false, at, alerts, ref activity);
            item.Previous = row;
            item.Blocked = row.Weekly == 0;
            item.Measured = shorter ?? weekly ?? 0;
            if (item.Working(now)) activity = true;
        }
        if (account.GroupOf(!account.OthersWork).Dropped > account.GroupOf(account.OthersWork).Dropped) account.Turn(!account.OthersWork);
        return activity;
    }

    /// <summary>One failed poll is no reason to lose good numbers. What has been reset since then is not known any more.</summary>
    private static void Keep(ServiceLimits item, long now)
    {
        if (item.Now.WeeklyReset <= now) item.Now = item.Now with { Weekly = null, WeeklyReset = null };
        if (item.Now.ShortReset <= now) item.Now = item.Now with { Short = null, ShortReset = null };
        item.Blocked = item.Now.Weekly == 0;
    }

    private static double? Take(ServiceLimits item, Service service, bool other, Reading? before, Reading row, bool weekly, long at,
        List<LimitAlert> alerts, ref bool activity)
    {
        var window = weekly ? item.WeeklyWindow : item.ShortWindow;
        var (value, reset) = weekly ? (row.Weekly, row.WeeklyReset) : (row.Short, row.ShortReset);
        if (value is not { } left) return null;
        var (old, oldReset) = weekly ? (before?.Weekly, before?.WeeklyReset) : (before?.Short, before?.ShortReset);
        var renewed = old is { } was && (reset > oldReset + Jitter || at >= oldReset || left > was);
        if (renewed) window.Samples.Clear();
        window.Samples.Add((at, left));
        while (window.Samples.Count > 2 && window.Samples[1].At <= at - Span) window.Samples.RemoveAt(0);
        var first = window.Samples[0];
        var pace = Math.Max(0, first.Value - left) * 60 / Math.Max(Shortest, at - first.At);
        if (old is { } previous)
        {
            if (!renewed && left < previous) (activity, item.DroppedAt, item.Dropped) = (true, at, item.Dropped + previous - left);
            else if (renewed && !weekly && left > previous) item.RefilledFrom = previous;
        }
        // A little more than before is only a correction. With the week at zero, full 5 hours are of no use.
        if (window.Last is { } last && left - last >= Risen && (weekly || row.Weekly != 0)) item.recharged.Add((weekly, last, left));
        window.Last = left;
        // One alert for one low period, even when an answer is missing in between.
        if (left <= LowLevel && (!window.Low || reset > window.LowReset + Jitter)) alerts.Add(new LimitAlert(service, weekly, left, other));
        window.Low = left <= LowLevel;
        window.LowReset = reset ?? window.LowReset;
        return pace;
    }

    private static Reading Clean(Reading row) => row with { Weekly = Percent(row.Weekly), Short = Percent(row.Short) };
    private static double? Percent(double? value) => value is >= 0 and <= 100 ? value : null;

    public const long Week = 604800, FiveHours = 18000;

    /// <summary>
    /// What can really be spent now, as a part of the 5-hour quota: the week may end before it.
    /// Ratio is the part of the week that one full 5-hour quota costs.
    /// </summary>
    public static double? Boiler(double? weekly, double? shorter, double ratio) =>
        shorter is not { } left ? null : weekly is { } week && ratio > 0 ? Math.Min(left, week / ratio) : left;

    /// <summary>Percent that would be left now if the quota were used evenly until its reset.</summary>
    public static double? Even(long? reset, long now, long length) =>
        reset is { } at && at > now ? Math.Min(100, 100.0 * (at - now) / length) : null;
}
