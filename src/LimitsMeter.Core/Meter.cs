using System.Globalization;

namespace LimitsMeter.Core;

/// <summary>Why the services are not asked: the person has switched it off, or the network is paid by traffic.</summary>
public enum Hold { None, Off, Metered }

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
        new(null, null, null, null, ReadingState.Error, ReadingState.SignIn, After: 1900),
    ];
    /// <summary>What the files tell about every account without a question; null: only look() is there.</summary>
    private readonly Func<IReadOnlyList<Account>, Task<Sight>>? sight;
    /// <summary>Windows counts the traffic of this network.</summary>
    private readonly Func<Task<bool>>? metered;
    /// <summary>Changes when somebody signs in or out.</summary>
    private readonly Func<Account, string?>? signIn;
    private const long LookEvery = 30;
    private readonly Func<long> clock;
    private readonly Func<IReadOnlyList<Service>, Task<Dictionary<Service, Reading>>> ask;
    private readonly Func<Task<Dictionary<Service, long>>> look;
    private readonly Machine[] machines = [new(2.4, 0), new(.35, 2), new(1.2, 1), new(1.2, 3)];
    private static readonly (Service Service, bool Other)[] Sides = [(Service.Codex, false), (Service.Claude, false), (Service.Antigravity, false), (Service.Antigravity, true)];
    private readonly History history;
    private long demoWeek, demoHours, demoClock, nextLook;
    private IReadOnlyList<Service> questioned = [];
    private int sample;
    private bool busy, looking, looked, limited, watching = true;
    private string updated = "--";

    public Meter(bool demo, Func<long> clock, Func<IReadOnlyList<Service>, Task<Dictionary<Service, Reading>>> ask, Func<Task<Dictionary<Service, long>>> look, History? history = null,
        Func<Account, Task<Reading>>? askAccount = null, Func<IReadOnlyList<Account>, Task<Sight>>? sight = null, Func<Account, string?>? signIn = null, Func<Task<bool>>? metered = null)
    {
        (this.sight, this.signIn, this.metered) = (sight, signIn, metered);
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

    /// <summary>One that has just been switched on is asked at once, if nothing is known about it.</summary>
    public void Show(IReadOnlyList<Service> services)
    {
        if (services.SequenceEqual(Shown)) return;
        Shown = services;
        AskDue();
        ReadingsChanged?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>Why nobody is asked now. A question of the person goes through all the same.</summary>
    public Hold Held => !watching ? Hold.Off : limited ? Hold.Metered : Hold.None;

    /// <summary>Switched off, the widget starts nothing and looks at nothing: the last numbers stay with their time.</summary>
    public void Watch(bool on)
    {
        if (on == watching || Demo) return;
        (watching, looked, nextLook) = (on, false, 0);
        Still();
        Aim();
        ReadingsChanged?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>All numbers on the cards are those of Busy Eyebright.</summary>
    public bool FromBoard => Shown.All(service => Card(service).Limits.GroupOf(false).Now is { Shared: true, State: ReadingState.Ok });

    private void Still()
    {
        foreach (var place in places.Values)
        {
            foreach (var other in new[] { false, true }) place.Limits.GroupOf(other).Still = Held != Hold.None;
            if (Held != Hold.None) LimitModel.Activity(place.Limits, null, clock()); // Nobody looks whether it works.
        }
    }

    /// <summary>What was known the last time. It is shown until somebody tells more.</summary>
    public void Restore(IEnumerable<(Account Account, bool Other, Reading Reading)> rows)
    {
        foreach (var (account, other, reading) in rows)
            if (places.TryGetValue((account.Service, account.Id), out var place) && place.Limits.GroupOf(other) is { GoodAt: 0 } limits && clock() - reading.Observed is >= 0 and < LimitModel.Week)
            {
                (limits.Now, limits.GoodAt, limits.Blocked) = (reading with { Observed = null }, reading.Observed!.Value, reading.Weekly == 0);
                place.Limits.Grouped |= other;
            }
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
    /// <summary>A click on it asks at once.</summary>
    public string Footer => (Demo ? $"Пример {sample} из {Samples.Length}, клик — следующий"
        : busy ? $"Спрашиваю {string.Join(" и ", questioned)}…"
        : Held == Hold.Off ? "Слежение выключено, клик — спросить"
        : Held == Hold.Metered ? "Лимитная сеть, клик — спросить"
        : $"Обновлено {updated}{(NextPoll is var next && next < long.MaxValue ? $", снова через {Wait(Math.Max(0, next - clock()))}" : "")}") + (Paused ? "  /  пауза" : "");

    private static string Wait(long seconds) => seconds < 120 ? $"{seconds} с" : seconds < 7200 ? $"{seconds / 60} мин" : $"{seconds / 3600} ч";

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

    private long NextPoll => Shown.Min(service => Due(Card(service)));

    /// <summary>When the next background check is due; a static widget needs no display heartbeat. Null: nothing is going to happen by itself.</summary>
    public TimeSpan? UntilNextTick
    {
        get
        {
            if (Demo || Held == Hold.Off) return null;
            var due = looking ? long.MaxValue : nextLook;
            if (Held == Hold.None && looked)
            {
                if (!busy) due = Math.Min(due, NextPoll);
                if (!asking) due = Waiting().Select(Due).Append(due).Min();
            }
            return due == long.MaxValue ? null : TimeSpan.FromSeconds(Math.Max(.05, due - clock()));
        }
    }

    public void Tick()
    {
        if (!Demo && watching)
        {
            if (!looking && clock() >= nextLook) Look();
            AskDue();
        }
        Aim();
    }

    /// <summary>Asks about everybody whose time has come. Not before the first look: perhaps nobody has to be asked.</summary>
    private void AskDue()
    {
        if (Demo || Held != Hold.None || !looked) return;
        if (!busy && Shown.Where(service => clock() >= Due(Card(service))).ToArray() is { Length: > 0 } due) Ask(due);
        AskOthers();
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
    public void RefreshOthers()
    {
        if (Demo) return;
        foreach (var place in Waiting()) place.Wanted = true;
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
        foreach (var service in questioned) Begin(Card(service));
        Changed?.Invoke();
        var asked = questioned.Select(service => Card(service)).ToArray();
        var answers = await AskCards(asked);
        busy = false;
        // Another account may have come to the card in the meantime: these numbers are not its own.
        var moved = asked.Where(place => !OnCard(place)).Select(place => place.Account.Service).ToArray();
        foreach (var service in moved) answers.Remove(service);
        foreach (var place in asked)
            if (answers.TryGetValue(place.Account.Service, out var answer)) answers[place.Account.Service] = place.Account.Check(answer);
        if (answers.Values.Where(answer => answer.State == ReadingState.Ok).Max(answer => answer.Shared ? answer.Observed : clock()) is { } last) updated = TimeOf(last);
        // One that was not asked has not failed. One that is off loses its numbers in time, as before.
        Accept(answers, clock(), [.. moved, .. Shown.Where(service => asked.All(place => place.Account.Service != service))]);
        AskDue(); // One that has been switched on meanwhile.
    }

    /// <summary>A cheap look at the files: who works, and whose numbers are there already.</summary>
    private async void Look()
    {
        (looking, nextLook) = (true, clock() + LookEvery);
        var counted = metered != null && await metered();
        var seen = counted || !watching ? null : sight != null ? await sight([.. places.Values.Where(place => Shown.Contains(place.Account.Service)).Select(Known)])
            : new Sight((await look()).ToDictionary(item => (item.Key, ""), item => item.Value), new Dictionary<(Service, string), Reading>());
        looking = false;
        if (!watching) return; // Switched off meanwhile.
        if (counted != limited)
        {
            limited = counted;
            Still();
            ReadingsChanged?.Invoke();
        }
        if (seen != null) See(seen);
        looked = true;
        AskDue();
        Aim();
        Changed?.Invoke();
    }

    private void See(Sight seen)
    {
        var now = clock();
        foreach (var ((service, _), place) in places)
        {
            var age = Shown.Contains(service) ? AgeOf(place, seen) : null;
            if (age is { } seconds) place.Active = Math.Max(place.Active, now - seconds);
            LimitModel.Activity(place.Limits, age, now);
            place.Moved = service == Service.Codex && place.Asked > 0 && signIn?.Invoke(place.Account) != place.SignIn;
        }
        var ready = seen.Ready.Select(item => (Place: places.GetValueOrDefault(item.Key), Row: item.Value)).Where(item => item.Place != null && News(item.Place, item.Row))
            .Select(item => (Place: item.Place!, Row: item.Place!.Account.Check(item.Row))).ToArray();
        foreach (var (place, row) in ready.Where(item => !OnCard(item.Place))) Accept(place, row, now);
        // One that is just being asked will tell by itself.
        var cards = ready.Where(item => OnCard(item.Place) && !(busy && questioned.Contains(item.Place.Account.Service))).ToDictionary(item => item.Place.Account.Service, item => item.Row);
        if (cards.Count == 0) return;
        updated = TimeOf(cards.Values.Max(row => row.Observed)!.Value);
        Accept(cards, now, [.. LimitModel.Services.Where(service => !cards.ContainsKey(service))]);

        // During work Codex writes with every answer; once a minute is enough.
        bool News(Place place, Reading row) => Shown.Contains(place.Account.Service) && place.Limits.GroupOf(false) is var known
            && row.Observed > known.GoodAt + (known.Working(now) && place.Account.Service == Service.Codex ? 59 : 0);
    }

    private static string TimeOf(long at) => DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    private void Accept(Dictionary<Service, Reading> answers, long now, IReadOnlyCollection<Service>? skip = null)
    {
        var alerts = Model.Accept(answers, now, skip);
        var heard = LimitModel.Services.Where(service => skip?.Contains(service) != true).Select(Card).ToArray();
        foreach (var place in heard) Note(place);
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
