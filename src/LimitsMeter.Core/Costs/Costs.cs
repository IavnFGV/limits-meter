namespace LimitsMeter.Core.Costs;

/// <summary>Keeps the spending and the prices up to date and adds them up for the window with the history.</summary>
public sealed class Costs
{
    /// <summary>By the official rates 25 credits of Codex buy as many tokens as one dollar does in the API.</summary>
    public const double DollarsPerCredit = .04;
    private const long Day = 86400, Often = 300, TryAgain = 3600;
    private readonly Spending spending;
    private readonly Prices prices;
    private readonly Func<IEnumerable<LogFolder>> folders;
    private readonly Func<Uri, Task<string?>> page;
    private readonly Func<long> clock;
    private readonly Calls calls;
    private long scanned, asked;
    private readonly Dictionary<Service, DateOnly> strange = [];

    /// <summary>Raised where Refresh was called.</summary>
    public event Action? Changed;
    public bool Busy { get; private set; }
    /// <summary>The logs have been read at least once since the start.</summary>
    public bool Known => scanned > 0;

    /// <param name="page">Text of an official page with prices, null when it could not be read.</param>
    public Costs(Spending spending, Prices prices, Func<IEnumerable<LogFolder>> folders, Func<Uri, Task<string?>> page, Func<long> clock, Calls? calls = null) =>
        (this.spending, this.prices, this.folders, this.page, this.clock, this.calls) = (spending, prices, folders, page, clock, calls ?? Calls.Nobody);

    /// <summary>Once a day is enough while nobody looks: programs keep their logs for weeks.</summary>
    /// <param name="looking">Somebody looks at the sums now.</param>
    public async Task Refresh(bool looking)
    {
        var now = clock();
        if (Busy) return;
        var read = now - scanned >= (looking ? Often : Day);
        var today = Spending.DayOf(now);
        var old = now - asked < TryAgain ? [] : LimitModel.Services.Where(service => prices.CheckedOn(service) < today && strange.GetValueOrDefault(service) < today).ToArray();
        if (!read && old.Length == 0) return;
        Busy = true;
        Changed?.Invoke();
        try
        {
            if (read)
            {
                await calls.Follow("costs_scan", () => Task.Run(() => { spending.Scan(folders(), now); return true; }), _ => ("Ok", true, null), often: true);
                scanned = now;
                Changed?.Invoke(); // The sums need not wait for the network.
            }
            if (old.Length > 0)
            {
                asked = now;
                var pages = await Task.WhenAll(old.Select(service => calls.Follow($"prices_{Usage.Name(service)}", () => page(Prices.Pages[service]),
                    text => text == null ? ("NoAnswer", false, null) : ("Ok", true, null))));
                await Task.Run(() =>
                {
                    foreach (var (service, text) in old.Zip(pages))
                        if (text != null && prices.Learn(service, text, today) == null) strange[service] = today; // It looks different now: in an hour it would be the same.
                });
            }
        }
        finally
        {
            Busy = false;
            Changed?.Invoke();
        }
    }

    /// <summary>Asks for a public page as any reader would; nothing about the user or the spending is sent.</summary>
    public static async Task<string?> ReadPage(Uri address)
    {
        using var http = new HttpClient(new SocketsHttpHandler { UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(15) })
            { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 4 * 1024 * 1024 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("LimitsMeter");
        try { return await http.GetStringAsync(address); }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException) { return null; }
    }

    public Sum Total(Service service, long from, AccountFilter? account = null) => spending.Total(service, from, prices, account);
    public IReadOnlyList<string?> Accounts(Service service) => spending.Accounts(service);

    /// <summary>The service has just told who is signed in to this folder.</summary>
    public void Saw(string folder, string email, long at)
    {
        if (spending.Saw(SignIns.KeyOf(folder), at, email)) _ = Task.Run(spending.Keep); // The logs will not tell it later.
    }

    /// <summary>Until the widget had several accounts, every record of the limits was of the usual sign-in, so they tell its past.</summary>
    /// <param name="until">When the second account came.</param>
    public void Recall(string folder, IEnumerable<HistorySample> records, long until)
    {
        var signIn = SignIns.KeyOf(folder);
        if (spending.KnowsLogin(signIn)) return;
        foreach (var record in records.Where(record => record.At < until && record.Reading.Account != null).OrderBy(record => record.At)) spending.Saw(signIn, record.At, record.Reading.Account!);
    }
    public long? First(Service service) => spending.First(service);
    /// <summary>New prices of the last 30 days for the models that were at work.</summary>
    public IReadOnlyList<Price> NewPrices(Service service) =>
        [.. spending.Models(service).Select(model => prices.ChangedSince(model, Spending.DayOf(clock() - 30 * Day))).OfType<Price>().DistinctBy(price => price.Model)];
    /// <summary>Prices of every model, the ones that were at work first, the busiest at the top.</summary>
    public IReadOnlyList<(IReadOnlyList<Price> Prices, bool Used)> PriceHistory(Service service)
    {
        var used = spending.Models(service).Select((model, place) => (Name: prices.Of(model, Spending.DayOf(clock()))?.Model, place))
            .Where(model => model.Name != null).DistinctBy(model => model.Name).ToDictionary(model => model.Name!, model => model.place);
        return [.. prices.History(service, used.Keys).Select(history => (history, used.ContainsKey(history[0].Model)))
            .OrderBy(model => used.GetValueOrDefault(model.history[0].Model, int.MaxValue))];
    }
    public DateOnly PricesOf(Service service) => prices.CheckedOn(service);

    /// <summary>Fictional requests; reads and writes nothing.</summary>
    public static Costs Demo(long now)
    {
        var spending = new Spending(null);
        var random = new Random(87);
        const ulong home = 1, work = 2;
        foreach (var (signIn, email) in new[] { (home, "home@example.com"), (work, "work@example.com") }) spending.Saw(signIn, 0, email);
        string[][] models = [["gpt-6.2-sol", "gpt-5.6-sol", "gpt-6-astra", "gpt-6.1-terra"], ["claude-opus-5-6", "claude-sonnet-5-6", "claude-haiku-5-5"], ["gemini-4-carbon", "gemini-3.8-flash"]];
        for (var i = 0; i < 1400; i++)
            foreach (var service in LimitModel.Services)
                spending.Add(LogReader.Key($"{service}{i}"), new(service, now - (long)(i * 23.0 * Day / 1400), models[(int)service][i % 10 < 6 ? 0 : i % models[(int)service].Length], random.Next(200, 3000), random.Next(500, 4000), 0,
                    random.Next(20000, 160000), random.Next(200, 1800), SignIn: service == Service.Antigravity ? 0 : i % 40 == 7 ? 0 : i % 3 == 1 ? work : home));
        return new(spending, new Prices(), () => [], _ => Task.FromResult<string?>(null), () => now) { scanned = now, asked = now };
    }
}
