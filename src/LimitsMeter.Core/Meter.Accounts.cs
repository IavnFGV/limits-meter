namespace LimitsMeter.Core;

/// <summary>Several accounts of one service: one is on the card and in the model, the others are asked now and then.</summary>
public sealed partial class Meter
{
    private sealed class Place(Account account, AccountLimits limits)
    {
        public Account Account = account;
        public readonly AccountLimits Limits = limits;
        public long Next, Asked;
        /// <summary>In a row.</summary>
        public int Failures;
        public string? SignIn;
    }

    /// <summary>Nobody watches these numbers turn, so they are asked less often.</summary>
    private const long Often = 300, Seldom = 600, AfterFull = 15;
    private readonly Func<Account, Task<Reading>>? askAccount;
    private readonly Dictionary<(Service Service, string Id), Place> places = [];
    private bool asking;

    private bool OnCard(Place place) => Model.Of(place.Account.Service) == place.Limits;
    private Place Card(Service service) => places.Values.First(place => place.Account.Service == service && OnCard(place));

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
            Card(account.Service).Next = clock() + Shortest;
            Model.Put(account.Service, known.Limits);
            foreach (var side in Sides.Where(side => side.Service == account.Service)) MachineOf(side.Service, side.Other).Settle();
            turned |= Shown.Contains(account.Service);
        }
        foreach (var key in places.Where(item => !OnCard(item.Value) && item.Key.Id != "" && !accounts.Any(account => (account.Service, account.Id) == item.Key)).Select(item => item.Key).ToArray())
            places.Remove(key);
        if (turned)
        {
            if (!Demo && busy) again = true;
            else if (!Demo) Ask();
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
            place.Next = 0;
            AskOthers();
        }
    }

    /// <summary>
    /// The session files tell about the usual sign-in of the program only. Another account on the card works together with them
    /// when it is the same one, signed in twice.
    /// </summary>
    private bool Local(Service service) => Card(service) is var card && (card.Account.Main || Same(card, places[(service, "")]));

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
        while (Waiting().Where(place => clock() >= place.Next).MinBy(place => place.Next) is { } place)
        {
            place.Asked = clock();
            place.Next = place.Asked + Seldom; // Also when it leaves the card before the answer.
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
        var spent = LimitModel.Accept(place.Limits, place.Account.Service, answer, now, alerts);
        Note(place);
        place.Next = Next(answer, now, place.Account.Service == Service.Codex ? Rest(place) : spent ? Often : Seldom, place.Limits, now);
        Record(place, now);
        Tell(alerts.Where(_ => place.Account.Recharge != Recharge.Off && !Double(place)).Select(alert => LowText(place, alert)).Concat(RechargeTexts(place)));
    }

    /// <summary>A quota that comes back is noticed at once, not at the next usual poll.</summary>
    private static long AfterReset(AccountLimits limits, long now) => new[] { limits.GroupOf(false).Now, limits.GroupOf(true).Now }
        .SelectMany(row => new[] { row.WeeklyReset, row.ShortReset }).Where(reset => reset > now).Select(reset => reset!.Value + AfterFull).DefaultIfEmpty(long.MaxValue).Min();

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
