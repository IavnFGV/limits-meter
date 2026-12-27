using System.Globalization;

namespace LimitsMeter.Core;

/// <summary>
/// The whole widget without a window: when to ask, what to show and how fast to turn.
/// Tick is called every second, Frame only while something moves.
/// </summary>
public sealed partial class Meter
{
    private sealed record Sample(double? CodexWeekly, double? CodexShort, double? ClaudeWeekly, double? ClaudeShort,
        ReadingState Codex = ReadingState.Ok, ReadingState Claude = ReadingState.Ok, long After = 60,
        double? AntigravityWeekly = null, double? AntigravityShort = null, double? OtherWeekly = null, double? OtherShort = null);

    private static readonly Sample[] Samples =
    [
        new(94, 86, 55, 12, AntigravityWeekly: 48, AntigravityShort: 77, OtherWeekly: 85, OtherShort: 60), new(92, 82, 53, 10, AntigravityWeekly: 47, AntigravityShort: 74, OtherWeekly: 85, OtherShort: 60),
        // Now the other group of Antigravity is spent, and its card turns over.
        new(89, 70, 52, 8, AntigravityWeekly: 47, AntigravityShort: 74, OtherWeekly: 83, OtherShort: 52), new(89, 100, 52, 100, AntigravityWeekly: 47, AntigravityShort: 74, OtherWeekly: 81, OtherShort: 45),
        new(20, 70, 20, 70, AntigravityWeekly: 16, AntigravityShort: 100, OtherWeekly: 81, OtherShort: 100), new(10, 100, 1, 50, AntigravityWeekly: 9, AntigravityShort: 40, OtherWeekly: 81, OtherShort: 100),
        new(0, 42, 0, 42, AntigravityWeekly: 0, AntigravityShort: 30, OtherWeekly: 80, OtherShort: 97), new(100, 100, 100, 100, AntigravityWeekly: 100, AntigravityShort: 100, OtherWeekly: 100, OtherShort: 100),
        new(60, 0, 82, 64, AntigravityWeekly: 70, AntigravityShort: 0, OtherWeekly: 98, OtherShort: 90),
        new(null, null, null, null, ReadingState.Error, ReadingState.Error, After: 720), // The last good numbers stay for a while.
        new(null, null, null, null, ReadingState.Error, ReadingState.SignIn, After: 1500),
    ];
    /// <summary>When another program has measured an account, if it does that now.</summary>
    private readonly Func<Account, long?>? measured;
    /// <summary>Changes when somebody signs in or out.</summary>
    private readonly Func<Account, string?>? signIn;
    private const long LookEvery = 30, Shortest = 60;
    private readonly Func<long> clock;
    private readonly Func<IReadOnlyList<Service>, Task<Dictionary<Service, Reading>>> ask;
    private readonly Func<Task<Dictionary<Service, long>>> look;
    private readonly Machine[] machines = [new(2.4, 0), new(.35, 2), new(1.2, 1), new(1.2, 3)];
    private static readonly (Service Service, bool Other)[] Sides = [(Service.Codex, false), (Service.Claude, false), (Service.Antigravity, false), (Service.Antigravity, true)];
    private readonly History history;
    private long demoWeek, demoHours, demoClock, nextLook;
    private readonly long[] nextPoll = new long[3], started = new long[3];
    private IReadOnlyList<Service> questioned = [];
    private int sample;
    private bool busy, looking, again, codexWorked;
    private string updated = "--";

    public Meter(bool demo, Func<long> clock, Func<IReadOnlyList<Service>, Task<Dictionary<Service, Reading>>> ask, Func<Task<Dictionary<Service, long>>> look, History? history = null,
        Func<Account, Task<Reading>>? askAccount = null, Func<Account, long?>? measured = null, Func<Account, string?>? signIn = null)
    {
        this.signIn = signIn;
        this.measured = measured;
        (Demo, this.clock, this.ask, this.look, this.askAccount) = (demo, clock, ask, look, askAccount);
        foreach (var service in LimitModel.Services) places[(service, "")] = new Place(new Account(service, OnCard: true), Model.Of(service));
        this.history = history ?? new History(null, 0);
        demoClock = clock() - 60;
        // Until something is spent again, the group that was spent last.
        if (Last(LimitModel.OtherGroup) > Last(null)) Model.Turn(true);
        if (demo) NextSample();

        long Last(string? group) => this.history.Samples(Service.Antigravity, group) is { Count: > 0 } rows ? rows[^1].At : 0;
    }

    /// <summary>The name of the group that is being spent; null when the service has only one.</summary>
    public string? GroupOf(Service service) => service != Service.Antigravity || !Model.Grouped ? null : Model.Turned ? LimitModel.OtherGroup : LimitModel.OwnGroup;

    /// <summary>The services that are switched on. The others are not asked and give no alerts.</summary>
    public IReadOnlyList<Service> Shown { get; private set; } = LimitModel.Services;

    /// <summary>One that has just been switched on is asked at once.</summary>
    public void Show(IReadOnlyList<Service> services)
    {
        if (services.SequenceEqual(Shown)) return;
        var added = services.Except(Shown).Any();
        Shown = services;
        if (added && !Demo)
        {
            if (busy) again = true; // The question on its way is without the new one.
            else Ask();
        }
        ReadingsChanged?.Invoke();
        Changed?.Invoke();
    }

    public static int SampleCount => Samples.Length;
    public bool Demo { get; }
    public bool Paused { get; private set; }
    public LimitModel Model { get; } = new();
    /// <param name="other">The second engine of Antigravity.</param>
    public Machine MachineOf(Service service, bool other = false) => machines[other ? 3 : (int)service];
    /// <summary>The wheel that both engines of Antigravity turn.</summary>
    public Twin Twin { get; } = new();
    private ServiceLimits LimitsOf(Service service, bool other) => service == Service.Antigravity ? Model.GroupOf(other) : Model[service];
    /// <summary>A wheel turns or a boiler is being filled: frames are needed often.</summary>
    public bool Moving => !Paused && Shown.Any(Turns);
    public bool Turns(Service service) => MachineOf(service).Moving || service == Service.Antigravity && (MachineOf(service, true).Moving || Twin.Moving);
    /// <summary>Something is to be drawn again and again, at least the water.</summary>
    public bool Alive(Service service) => !Paused && (Turns(service) || Sides.Any(side => side.Service == service && LimitsOf(service, side.Other).HasWater));
    /// <summary>The numbers or the state of the machines have changed.</summary>
    public event Action? Changed;
    /// <summary>An actual poll or demo sample finished, including a failed reading.</summary>
    public event Action? ReadingsChanged;
    /// <summary>One message for everything that has become low at the same moment.</summary>
    public event Action<string>? Alert;
    /// <summary>Time of the numbers: in the demo it is made up as well.</summary>
    public long Now => Demo ? demoClock : clock();

    public bool Busy => busy;
    public string Footer => (Demo ? $"Пример {sample} из {Samples.Length}, клик — следующий"
        : busy ? $"Спрашиваю {string.Join(" и ", questioned)}…" : $"Обновлено {updated}, снова через {Math.Max(0, NextPoll - clock())} с") + (Paused ? "  /  пауза" : "");

    /// <summary>Used until the history is long enough to measure the share of each service.</summary>
    public double UsualShare { get; set; } = .2;
    public double ShareOf(Service service) => MeasuredShare(service) ?? UsualShare;
    public double? MeasuredShare(Service service) => history.Share(service, Model[service].Now.Account);

    public CardText TextOf(Service service, string title) => CardText.For(title, service, Model[service], Now, ShareOf(service));

    /// <summary>What the level and the line in a vessel mean; null when there are no numbers.</summary>
    /// <param name="other">Which group of Antigravity; null is the one on the card.</param>
    public string? HintOf(Service service, bool weekly, bool tanks, bool? other = null)
    {
        var limits = other is { } group ? Model.GroupOf(group) : Model[service];
        return CardText.Hint(limits, Now, weekly, history.Share(service, limits.Now.Account) ?? UsualShare, tanks, day: other != null);
    }

    /// <summary>One group of Antigravity, for a card that shows both.</summary>
    public (Pasta.Portion Data, CardText Text) PartOf(bool other, string title)
    {
        var limits = Model.GroupOf(other);
        var share = history.Share(Service.Antigravity, limits.Now.Account) ?? UsualShare;
        return (Pasta.Portion.Of(limits, Now, share), CardText.For(title, Service.Antigravity, limits, Now, share));
    }

    /// <summary>Codex works here, so it is asked every minute; its open program answers.</summary>
    public bool CodexWorks => !Demo && Shown.Contains(Service.Codex) && Model[Service.Codex].Working(clock());

    private long IntervalOf(Service service) => service != Service.Codex ? Model.IntervalOf(service) : CodexWorks ? Shortest : Rest(Card(service));

    /// <summary>A failure is asked about again soon, but not all day long.</summary>
    private static long Rest(Place place) => place.Failures is > 0 and <= 3 || place.Limits.GroupOf(false).Now.State == ReadingState.Missing ? Seldom : LimitModel.CodexRest;

    private void Note(Place place)
    {
        place.Failures = place.Limits.GroupOf(false).Failed ? place.Failures + 1 : 0;
        place.SignIn = signIn?.Invoke(place.Account);
    }

    private long NextPoll => Shown.Min(service => nextPoll[(int)service]);

    /// <summary>When the next background check is due; a static widget needs no display heartbeat.</summary>
    public TimeSpan? UntilNextTick
    {
        get
        {
            if (Demo || (busy && looking)) return null;
            var due = busy ? nextLook : looking ? NextPoll : Math.Min(NextPoll, nextLook);
            if (!asking && Waiting().Select(place => (long?)place.Next).Min() is { } next) due = Math.Min(due, next);
            return TimeSpan.FromSeconds(Math.Max(.05, due - clock()));
        }
    }

    public void Tick()
    {
        var now = clock();
        if (!Demo && !busy && Shown.Where(service => now >= nextPoll[(int)service]).ToArray() is { Length: > 0 } due) Ask(due);
        if (!Demo && !looking && now >= nextLook) Look(now);
        if (!Demo) AskOthers();
        Aim();
    }

    public void Frame(double seconds)
    {
        if (Paused) return;
        var alive = Shown.Where(Alive).ToArray();
        foreach (var (service, other) in Sides.Where(side => alive.Contains(side.Service))) MachineOf(service, other).Step(seconds);
        if (alive.Contains(Service.Antigravity)) Twin.Step(seconds);
    }

    /// <summary>A pause stops only the picture: the numbers go on.</summary>
    public void Pause(bool paused)
    {
        Paused = paused;
        if (paused)
        {
            foreach (var machine in machines) machine.Settle();
            Twin.Settle();
        }
        Changed?.Invoke();
    }

    /// <summary>Asks at once; in the demo takes the next sample.</summary>
    public void RefreshNow()
    {
        if (Demo) NextSample();
        else if (!busy) Ask();
    }

    /// <summary>The same for the accounts that are not on a card.</summary>
    /// <param name="older">Only numbers older than these seconds.</param>
    public void RefreshOthers(long older = 0)
    {
        if (Demo) return;
        foreach (var place in places.Values.Where(place => clock() - place.Asked >= (older > 0 && place.Account.Service == Service.Codex ? LimitModel.CodexRest : older))) place.Next = 0;
        AskOthers();
    }

    private void NextSample()
    {
        sample = sample % Samples.Length + 1;
        var next = Samples[sample - 1];
        demoClock += next.After;
        if (sample == 1) (demoWeek, demoHours) = (demoClock + LimitModel.Week * 7 / 10, demoClock + LimitModel.FiveHours / 2);
        var answers = new Dictionary<Service, Reading>
        {
            [Service.Codex] = new(next.CodexWeekly, demoWeek, next.CodexShort, demoHours, State: next.Codex),
            [Service.Claude] = new(next.ClaudeWeekly, demoWeek, next.ClaudeShort, demoHours, State: next.Claude),
            [Service.Antigravity] = new(next.AntigravityWeekly, demoWeek, next.AntigravityShort, demoHours, State: next.Codex)
                { Other = next.OtherWeekly == null ? null : new(next.OtherWeekly, demoWeek + 86400, next.OtherShort, demoHours + 3600, State: next.Codex) },
        };
        foreach (var place in places.Values.Where(place => !(place.Account.Main && OnCard(place))))
        {
            var reading = place.Account.Main ? answers[place.Account.Service] : Invent(place.Account);
            if (OnCard(place)) answers[place.Account.Service] = reading;
            else Accept(place, reading, demoClock);
        }
        Accept(answers, demoClock);
    }

    // Both are void on purpose: an error must reach the window, not stay in a task that nobody looks at.
    /// <param name="services">Null: all that are switched on.</param>
    private async void Ask(IReadOnlyList<Service>? services = null)
    {
        (busy, questioned) = (true, services ?? Shown);
        foreach (var service in questioned) Card(service).Asked = clock();
        foreach (var service in questioned) (started[(int)service], nextPoll[(int)service]) = (clock(), clock() + Shortest);
        Changed?.Invoke();
        var asked = questioned.Select(service => Card(service)).ToArray();
        var answers = await AskCards(asked);
        busy = false;
        // Another account may have come to the card in the meantime: these numbers are not its own.
        var moved = asked.Where(place => !OnCard(place)).Select(place => place.Account.Service).ToArray();
        foreach (var service in moved) answers.Remove(service);
        foreach (var place in asked)
            if (answers.TryGetValue(place.Account.Service, out var answer)) answers[place.Account.Service] = place.Account.Check(answer);
        if (answers.Values.Where(answer => answer.State == ReadingState.Ok).Max(answer => answer.Shared ? answer.Observed : clock()) is { } last) updated = DateTimeOffset.FromUnixTimeSeconds(last).LocalDateTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        // One that was not asked has not failed. One that is off loses its numbers in time, as before.
        Accept(answers, clock(), [.. moved, .. Shown.Where(service => asked.All(place => place.Account.Service != service))]);
        if (!again) return;
        again = false;
        Ask();
    }

    /// <summary>A cheap look at the session files: polling becomes frequent as soon as somebody works.</summary>
    private async void Look(long now)
    {
        (looking, nextLook) = (true, now + LookEvery);
        var ages = await look();
        looking = false;
        // Work in a service that is off is no reason to hurry.
        if (Model.Activity(ages.Where(item => Shown.Contains(item.Key) && Local(item.Key)).ToDictionary(item => item.Key, item => item.Value), clock()))
            foreach (var service in Shown) nextPoll[(int)service] = Math.Min(nextPoll[(int)service], Math.Max(clock(), started[(int)service] + IntervalOf(service)));
        // Working lasts three minutes after the last record, so the end of the work has already been asked about.
        if (codexWorked && !CodexWorks) nextPoll[(int)Service.Codex] = Next(null, started[(int)Service.Codex], IntervalOf(Service.Codex), Model.Of(Service.Codex), clock());
        codexWorked = CodexWorks;
        foreach (var place in places.Values.Where(place => Shown.Contains(place.Account.Service) && (measured?.Invoke(place.Account) > place.Limits.GroupOf(false).GoodAt
            || place.Account.Service == Service.Codex && place.Asked > 0 && signIn?.Invoke(place.Account) != place.SignIn))) // The next usual question may be hours away.
            if (OnCard(place)) nextPoll[(int)place.Account.Service] = clock();
            else place.Next = clock();
        Aim();
        Changed?.Invoke();
    }

    /// <summary>A ready number counts from its own time, or it would be twice as old before anybody asks.</summary>
    private static long Next(Reading? answer, long started, long interval, AccountLimits limits, long now)
    {
        var due = answer is { Shared: true, Observed: { } at } ? at + interval > now ? at + interval : now + LookEvery : started + interval;
        return Math.Max(now + 1, Math.Min(due, AfterReset(limits, now)));
    }

    private void Accept(Dictionary<Service, Reading> answers, long now, IReadOnlyCollection<Service>? skip = null)
    {
        var (_, alerts) = Model.Accept(answers, now, skip);
        if (skip?.Contains(Service.Codex) != true) Note(Card(Service.Codex));
        foreach (var service in Shown.Where(service => skip?.Contains(service) != true))
            nextPoll[(int)service] = Next(answers.GetValueOrDefault(service), started[(int)service], IntervalOf(service), Model.Of(service), now);
        var heard = LimitModel.Services.Where(service => skip?.Contains(service) != true).Select(Card).ToArray();
        foreach (var place in heard) Record(place, now);
        if (!Paused)
        {
            foreach (var (service, other) in Sides.Where(side => skip?.Contains(side.Service) != true))
            {
                var (limits, machine) = (LimitsOf(service, other), MachineOf(service, other));
                if (limits is { Blocked: false, RefilledFrom: { } from }) machine.StartRefill(from);
                if (limits.Blocked || limits.Now.Short is null or 0) machine.Settle(); // Nothing to pour any more.
            }
            foreach (var alert in alerts) MachineOf(alert.Service, alert.Other).Flash(alert.Weekly);
        }
        Aim();
        ReadingsChanged?.Invoke();
        Changed?.Invoke();
        Tell(alerts.Select(alert => LowText(Card(alert.Service), alert)).Concat(heard.SelectMany(RechargeTexts)));
    }

    private void Aim()
    {
        foreach (var (service, other) in Sides) MachineOf(service, other).TargetRpm = Machine.RpmFor(Work(service, other));
        Twin.Aim(Work(Service.Antigravity, false), Work(Service.Antigravity, true));

        double? Work(Service service, bool other)
        {
            var limits = LimitsOf(service, other);
            // No steam without water: an empty 5-hour quota stops the engine.
            var runs = limits.Now.Short is null ? limits.Now.Weekly != null : limits.Now.Short > 0;
            return runs ? limits.Pace(Now) : null;
        }
    }
}
