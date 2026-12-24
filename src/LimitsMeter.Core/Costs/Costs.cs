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
    private long scanned, asked;

    /// <summary>Raised where Refresh was called.</summary>
    public event Action? Changed;
    public bool Busy { get; private set; }
    /// <summary>The logs have been read at least once since the start.</summary>
    public bool Known => scanned > 0;

    /// <param name="page">Text of an official page with prices, null when it could not be read.</param>
    public Costs(Spending spending, Prices prices, Func<IEnumerable<LogFolder>> folders, Func<Uri, Task<string?>> page, Func<long> clock) =>
        (this.spending, this.prices, this.folders, this.page, this.clock) = (spending, prices, folders, page, clock);

    /// <summary>Once a day is enough while nobody looks: programs keep their logs for weeks.</summary>
    /// <param name="looking">Somebody looks at the sums now.</param>
    public async Task Refresh(bool looking)
    {
        var now = clock();
        if (Busy) return;
        var read = now - scanned >= (looking ? Often : Day);
        var today = Spending.DayOf(now);
        var old = now - asked < TryAgain ? [] : LimitModel.Services.Where(service => prices.CheckedOn(service) < today).ToArray();
        if (!read && old.Length == 0) return;
        Busy = true;
        Changed?.Invoke();
        try
        {
            if (read)
            {
                var places = folders().ToArray();
                await Task.Run(() => spending.Scan(places, now));
                scanned = now;
                Changed?.Invoke(); // The sums need not wait for the network.
            }
            if (old.Length > 0)
            {
                asked = now;
                var pages = await Task.WhenAll(old.Select(service => page(Prices.Pages[service])));
                await Task.Run(() => { foreach (var (service, text) in old.Zip(pages)) if (text != null) prices.Learn(service, text, today); });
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

    public Sum Total(Service service, long from) => spending.Total(service, from, prices);
    public long? First(Service service) => spending.First(service);
    /// <summary>New prices of the last 30 days for the models that were at work.</summary>
    public IReadOnlyList<Price> NewPrices(Service service) =>
        [.. spending.Models(service).Select(model => prices.ChangedSince(model, Spending.DayOf(clock() - 30 * Day))).OfType<Price>().DistinctBy(price => price.Model)];
    public DateOnly PricesOf(Service service) => prices.CheckedOn(service);

    /// <summary>Fictional requests; reads and writes nothing.</summary>
    public static Costs Demo(long now)
    {
        var spending = new Spending(null);
        var random = new Random(87);
        string[] models = ["gpt-6.2-sol", "claude-opus-5-6", "gemini-4-carbon"];
        for (var i = 0; i < 1400; i++)
            foreach (var service in LimitModel.Services)
                spending.Add(LogReader.Key($"{service}{i}"), new(service, now - (long)(i * 23.0 * Day / 1400), models[(int)service], random.Next(200, 3000), random.Next(500, 4000), 0,
                    random.Next(20000, 160000), random.Next(200, 1800)));
        return new(spending, new Prices(), () => [], _ => Task.FromResult<string?>(null), () => now) { scanned = now, asked = now };
    }
}
