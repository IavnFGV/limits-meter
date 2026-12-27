namespace LimitsMeter.Core;

/// <summary>Several accounts of one service: one is on the card and in the model, the others are asked now and then.</summary>
public sealed partial class Meter
{
    private sealed class Place(Account account, AccountLimits limits)
    {
        public Account Account = account;
        public readonly AccountLimits Limits = limits;
        /// <summary>When it was asked last, and when somebody last worked with it.</summary>
        public long Asked, Active;
        /// <summary>The person has asked for it.</summary>
        public bool Wanted;
        /// <summary>In a row.</summary>
        public int Failures;
        public string? SignIn;
        /// <summary>Somebody has signed in since the last question: perhaps another person.</summary>
        public bool Moved;
    }

    /// <summary>
    /// How often a service is asked while somebody works with it, in seconds. Codex writes its limits down by itself,
    /// so it is asked once after the work, when a limit has been reset and after a new sign-in, but not more often than this.
    /// </summary>
    private long Every(Service service) => service switch { Service.Codex => 3 * 3600, Service.Antigravity => 900 * Slower, _ => 300 * Slower };

    /// <summary>The more of the network is used today, the less often: 10 MB have to be enough for a day of work, however many accounts work at once.</summary>
    private long Slower => (SpentToday?.Invoke() ?? 0) switch { < 5 << 20 => 1, < 15 << 19 => 2, < 9 << 20 => 6, _ => 12 };

    /// <summary>Bytes of the network that the questions and the pages have cost today.</summary>
    public Func<long>? SpentToday { get; init; }
    private const long Again = 600, AfterFull = 15, Patience = 60;
    private readonly Func<Account, Task<Reading>>? askAccount;
    private readonly Dictionary<(Service Service, string Id), Place> places = [];
    private bool asking;

    private bool OnCard(Place place) => Model.Of(place.Account.Service) == place.Limits;
    private Place Card(Service service) => places.Values.First(place => place.Account.Service == service && OnCard(place));

    /// <summary>
    /// When this account has to be asked; never while nobody works and nothing can have changed.
    /// Docs: README, "Откуда данные", and docs/cost.md.
    /// </summary>
    private long Due(Place place)
    {
        var (service, own) = (place.Account.Service, place.Limits.GroupOf(false));
        if (place.Wanted) return 0;
        if (place.Asked == 0 && !own.Now.Shared) return 0;
        if (place.Moved) return 0;
        if (own.Now.State == ReadingState.Missing) return place.Asked + Again; // Only a look whether it is there: nothing is started.
        if (place.Failures is > 0 and <= 3) return place.Asked + (own.Working(clock()) ? Math.Min(Again, Every(service)) : Again);
        var patience = own.Now.Shared ? Patience : 0; // Busy Eyebright asks at the same moments: let it be the first.
        var last = Math.Max(place.Asked, own.Failed ? 0 : own.GoodAt);
        var due = place.Active <= (service == Service.Codex ? place.Asked : last) ? long.MaxValue
            : (service == Service.Codex && !own.Working(clock()) ? place.Asked : last) + Every(service) + patience;
        // A full quota has nothing to get back.
        foreach (var row in new[] { own.Now, place.Limits.GroupOf(true).Now })
            foreach (var (left, reset) in new[] { (row.Weekly, row.WeeklyReset), (row.Short, row.ShortReset) })
                if (left < 100 && reset + AfterFull + patience > last) due = Math.Min(due, Math.Max(reset!.Value + AfterFull + patience, service == Service.Codex ? place.Asked + Every(service) : 0));
        return due;
    }

    private void Begin(Place place) => (place.Asked, place.Wanted, place.Moved) = (clock(), false, false);

    private void Note(Place place)
    {
        place.Failures = place.Limits.GroupOf(false).Failed ? place.Failures + 1 : 0;
        place.SignIn = signIn?.Invoke(place.Account);
    }

    /// <summary>What is known about an account, wherever it is shown.</summary>
    public AccountLimits? LimitsOf(Account account) => places.GetValueOrDefault((account.Service, account.Id))?.Limits;

    /// <summary>Everything the widget shows now, on the cards and in the quick view, each group of limits apart.</summary>
    internal IEnumerable<(Account Account, bool Other, ServiceLimits Limits, bool Grouped)> Seen() =>
        from place in places.Values
        where Shown.Contains(place.Account.Service) && (OnCard(place) || place.Account.Quick)
        orderby place.Account.Service, !place.Account.Main
        from other in place.Limits.Grouped ? new[] { false, true } : [false]
        select (place.Account, other, place.Limits.GroupOf(other), place.Limits.Grouped);

    /// <summary>The accounts the user has now. Another one on a card brings its own numbers with it and is asked at once.</summary>
    public void Use(IReadOnlyList<Account> accounts)
    {
        var turned = false;
        var agreed = new List<Account>();
        foreach (var account in accounts)
        {
            if (places.TryGetValue((account.Service, account.Id), out var known))
            {
                if (known.Account.Email != account.Email && known.Limits.GroupOf(false).Now.State == ReadingState.Stranger) agreed.Add(account);
                known.Account = account;
            }
            else
            {
                places[(account.Service, account.Id)] = known = new Place(account, new AccountLimits());
                if (Demo) Accept(known, Invent(account), demoClock);
            }
            if (!account.OnCard || OnCard(known)) continue;
            Model.Put(account.Service, known.Limits);
            foreach (var side in Sides.Where(side => side.Service == account.Service)) MachineOf(side.Service, side.Other).Settle();
            turned |= Shown.Contains(account.Service);
        }
        foreach (var key in places.Where(item => !OnCard(item.Value) && item.Key.Id != "" && !accounts.Any(account => (account.Service, account.Id) == item.Key)).Select(item => item.Key).ToArray())
            places.Remove(key);
        Still();
        if (turned)
        {
            AskDue();
            Aim();
        }
        foreach (var account in agreed) Refresh(account);
        ReadingsChanged?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>One account has just been signed in.</summary>
    public void Refresh(Account account)
    {
        if (Demo || !places.TryGetValue((account.Service, account.Id), out var place)) return;
        if (OnCard(place)) RefreshNow();
        else
        {
            place.Wanted = true;
            AskOthers();
        }
    }

    /// <summary>
    /// How long ago somebody worked with this account. The files of the usual sign-in tell about another one too
    /// when it is the same account, signed in twice.
    /// </summary>
    private long? AgeOf(Place place, Sight seen) =>
        seen.Ages.TryGetValue((place.Account.Service, place.Account.Id), out var age) ? age
        : places[(place.Account.Service, "")] is var main && main != place && Same(place, main) && seen.Ages.TryGetValue((place.Account.Service, ""), out age) ? age : null;

    /// <summary>With the address the service has told, also when no name was given to the account.</summary>
    private static Account Known(Place place) => place.Account with { Email = place.Account.Email ?? place.Limits.GroupOf(false).Now.Account };

    private static bool Same(Place one, Place two) => one.Limits.GroupOf(false).Now.Account is { } name && name == two.Limits.GroupOf(false).Now.Account;

    private IEnumerable<Place> Waiting() => askAccount == null ? [] : places.Values.Where(place => !OnCard(place)
        && Shown.Contains(place.Account.Service) && (place.Account.Quick || place.Account.Recharge != Recharge.Off));

    private async Task<Dictionary<Service, Reading>> AskCards(Place[] cards)
    {
        var usual = cards.Where(place => place.Account.Main).Select(place => place.Account.Service).ToArray();
        var others = cards.Where(place => !place.Account.Main && askAccount != null).Select(place => place.Account).ToArray();
        var asked = others.Select(account => askAccount!(account)).ToArray();
        var answers = usual.Length > 0 ? await ask(usual) : [];
        foreach (var (account, answer) in others.Zip(asked)) answers[account.Service] = await answer;
        return answers;
    }

    /// <summary>One after another: every question starts a program.</summary>
    private async void AskOthers()
    {
        if (asking) return;
        asking = true;
        while (Waiting().Where(place => place.Wanted || Held == Hold.None && looked && clock() >= Due(place)).MinBy(Due) is { } place)
        {
            Begin(place);
            var answer = await askAccount!(place.Account);
            if (OnCard(place) || !places.ContainsValue(place)) continue; // It is asked with the cards now, or removed.
            Accept(place, place.Account.Check(answer), clock());
            ReadingsChanged?.Invoke();
            Changed?.Invoke();
        }
        asking = false;
    }

    private void Accept(Place place, Reading answer, long now)
    {
        var alerts = new List<LimitAlert>();
        LimitModel.Accept(place.Limits, place.Account.Service, answer, now, alerts);
        Note(place);
        Record(place, now);
        Tell(alerts.Where(_ => place.Account.Recharge != Recharge.Off && !Double(place)).Select(alert => LowText(place, alert)).Concat(RechargeTexts(place)));
    }

    private void Record(Place place, long now)
    {
        if (Demo) return;
        foreach (var other in place.Account.Service == Service.Antigravity ? new[] { false, true } : [false])
            if (place.Limits.GroupOf(other) is { Failed: false, Now.State: ReadingState.Ok } limits) history.Add(place.Account.Service, limits.Now, Math.Min(now, limits.GoodAt));
    }

    private void Tell(IEnumerable<string> lines)
    {
        if (!Demo && string.Join("\n", lines) is { Length: > 0 } text) Alert?.Invoke(text);
    }

    /// <summary>The same account is signed in twice: one message is enough.</summary>
    private bool Double(Place place) => places.Values.TakeWhile(item => item != place).Any(item => item.Account.Service == place.Account.Service && Same(item, place));

    private string Title(Place place, bool other)
    {
        var service = place.Account.Service;
        var several = places.Keys.Count(key => key.Service == service) > 1;
        return service + (several ? $" · {place.Account.Label}" : "")
            + (service == Service.Antigravity && place.Limits.Grouped ? $" ({(other ? LimitModel.OtherGroup : LimitModel.OwnGroup)})" : "");
    }

    private string LowText(Place place, LimitAlert alert) =>
        $"{Title(place, alert.Other)}: лимит {(alert.Weekly ? "недели" : "5 часов")} на исходе, осталось {CardText.Percent(alert.Value)}";

    private IEnumerable<string> RechargeTexts(Place place)
    {
        if (place.Account.Recharge == Recharge.Off || Double(place)) yield break;
        foreach (var other in new[] { false, true })
            foreach (var (weekly, from, left) in place.Limits.GroupOf(other).Recharged)
                if (place.Account.Recharge == Recharge.Always || from <= LimitModel.LowLevel)
                    yield return $"{Title(place, other)}: лимит {(weekly ? "недели" : "5 часов")} перезарядился, доступно {CardText.Percent(left)}";
    }

    /// <summary>Numbers for the accounts of the demo: each has its own.</summary>
    private Reading Invent(Account account)
    {
        var place = places.Values.TakeWhile(item => item.Account != account).Count(item => item.Account.Service == account.Service && !item.Account.Main);
        var (week, hours) = (Math.Max(5, 72 - place * 31 - sample), Math.Max(0, 64 - place * 40 - sample * 3));
        return new(week, demoWeek + 40000, hours, demoHours + 2000, State: ReadingState.Ok)
            { Other = account.Service == Service.Antigravity ? new(week / 2, demoWeek + 90000, 100, demoHours, State: ReadingState.Ok) : null };
    }
}
