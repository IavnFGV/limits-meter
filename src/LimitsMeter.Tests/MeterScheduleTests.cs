using LimitsMeter.Core;

namespace LimitsMeter.Tests;

public sealed class MeterScheduleTests
{
    [Fact]
    public void Demo_does_not_need_a_background_tick()
    {
        var meter = new Meter(true, () => 1_800_000_000, _ => throw new InvalidOperationException(), () => throw new InvalidOperationException());
        Assert.Null(meter.UntilNextTick);
        meter.RefreshNow();
        Assert.Null(meter.UntilNextTick);
    }

    [Fact]
    public void Real_work_is_scheduled_only_when_an_activity_check_or_poll_is_due()
    {
        long now = 1_800_000_000;
        var polls = 0;
        var checks = 0;
        var redraws = 0;
        var meter = new Meter(false, () => now, _ =>
        {
            polls++;
            return Task.FromResult(new Dictionary<Service, Reading>());
        }, () =>
        {
            checks++;
            return Task.FromResult(new Dictionary<Service, long>());
        });
        meter.ReadingsChanged += () => redraws++;
        Assert.True(meter.UntilNextTick < TimeSpan.FromSeconds(1));
        meter.Tick();
        Assert.Equal((1, 1), (polls, checks));
        Assert.Equal(TimeSpan.FromSeconds(30), meter.UntilNextTick);
        now += 30;
        meter.Tick();
        Assert.Equal((1, 2, 1), (polls, checks, redraws));
    }

    private long now = 1_800_000_000;
    private readonly Dictionary<string, int> asked = [];
    private readonly Dictionary<(Service, string), long> ages = [];
    private readonly Dictionary<(Service, string), Reading> ready = [];
    private readonly Account[] accounts = [new(Service.Codex, OnCard: true), new(Service.Claude, OnCard: true), new(Service.Claude, "00000001", "а"), new(Service.Claude, "00000002", "б"), new(Service.Antigravity, OnCard: true)];
    private string signIn = "a";
    private bool counted;
    private ReadingState state = ReadingState.Ok;
    private double left = 90;
    private long reset, looks;

    private Meter Create(Expense? expense = null)
    {
        var meter = new Meter(false, () => now, services => Task.FromResult(services.ToDictionary(service => service, service => Answer(service.ToString()))),
            () => throw new InvalidOperationException(), null, account => Task.FromResult(Answer(account.Name)),
            _ => { looks++; return Task.FromResult(new Sight(ages, ready)); }, _ => signIn, () => Task.FromResult(counted)) { SpentToday = expense == null ? null : expense.TrafficToday };
        meter.Use(accounts);
        return meter;

        Reading Answer(string who)
        {
            asked[who] = asked.GetValueOrDefault(who) + 1;
            expense?.Asked(Enum.TryParse<Service>(who, out var service) ? service : Service.Claude);
            return state != ReadingState.Ok ? new(State: state) : new(left, now + 400000, left, reset > now ? reset : null, now, State: ReadingState.Ok);
        }
    }

    private string Pass(Meter meter, long seconds)
    {
        asked.Clear();
        for (var end = now + seconds; now < end; now += 5) meter.Tick();
        return string.Join(", ", asked.OrderBy(item => item.Key).Select(item => $"{item.Key} {item.Value}"));
    }

    /// <summary>Eight hours of work in Codex and in one account of Claude, then the evening and the night.</summary>
    [Fact]
    public void A_day_of_work_costs_few_questions_and_a_night_almost_none()
    {
        var meter = Create();
        Assert.Equal("Antigravity 1, Claude 1, Codex 1, а 1, б 1", Pass(meter, 600)); // Nothing is known at the start.
        Assert.Equal("", Pass(meter, 3600));

        ages[(Service.Claude, "00000001")] = ages[(Service.Codex, "")] = 5;
        asked.Clear();
        var day = new Dictionary<string, int>();
        for (var i = 0; i < 480; i++)
        {
            left -= .1;
            ready[(Service.Codex, "")] = new(left, now + 400000, left, now + 9000, now, ReadingState.Ok); // From its log.
            Pass(meter, 60);
            foreach (var (who, count) in asked) day[who] = day.GetValueOrDefault(who) + count;
            Assert.InRange(now - meter.Model[Service.Codex].GoodAt, 0, 120);
        }
        Assert.Equal(["а"], day.Keys);
        Assert.InRange(day["а"], 94, 97);
        Assert.Null(meter.Model[Service.Claude].Age(now)); // Nobody works with it, so its number is still true.

        ages.Clear();
        reset = now + 6 * 3600;
        Assert.Equal("Codex 1, а 1", Pass(meter, 1800)); // Once after the work.
        left = 100;
        // In the night only the limits that come back are asked about, each once.
        Assert.Equal("Codex 1, а 1", Pass(meter, 12 * 3600));
    }

    /// <summary>Three accounts of Claude, Codex and Antigravity work together. The questions become rare, but never stop.</summary>
    [Fact]
    public void The_heaviest_day_of_work_fits_into_ten_megabytes()
    {
        var morning = new DateTime(2026, 12, 27, 8, 0, 0);
        var start = now;
        var expense = new Expense(null, () => morning.AddSeconds(now - start), () => (new(0, 0, 0, 0), new(0, 0, 0, 0)), morning);
        expense.Loaded(220 * 1024); // The pages with prices.
        var meter = Create(expense);
        foreach (var account in accounts) ages[(account.Service, account.Id)] = 5;
        var hours = new List<string>();
        for (var i = 0; i < 8; i++)
        {
            left -= 5;
            ready[(Service.Codex, "")] = new(left, now + 400000, left, now + 9000, now, ReadingState.Ok);
            hours.Add(Pass(meter, 3600));
        }
        Assert.InRange(expense.TrafficToday() / 1048576.0, 6, 10);
        Assert.Contains("а 12, б 12", hours[1]);
        Assert.Contains("а 2, б 2", hours[7]);
        Pass(meter, 10 * 3600); // After midnight the count begins anew.
        Assert.InRange(expense.TrafficToday() / 1048576.0, 0, 5);
    }

    [Fact]
    public void Antigravity_is_asked_every_quarter_of_an_hour_while_it_works()
    {
        var meter = Create();
        Pass(meter, 600);
        ages[(Service.Antigravity, "")] = 5;
        Pass(meter, 900);
        Assert.Equal("Antigravity 4", Pass(meter, 3600));
        ages.Clear();
        Pass(meter, 900);
        Assert.Equal("", Pass(meter, 3600));
    }

    /// <summary>Codex is started after the work, but not more often than once in three hours; a new sign-in does not wait.</summary>
    [Fact]
    public void Codex_is_started_rarely()
    {
        var meter = Create();
        meter.Show([Service.Codex]);
        Assert.Equal("Codex 1", Pass(meter, 60));
        for (var i = 0; i < 6; i++) // Work and rest by turns.
        {
            ages[(Service.Codex, "")] = 5;
            ready[(Service.Codex, "")] = new(left, null, left--, null, now, ReadingState.Ok);
            Pass(meter, 600);
            ages.Clear();
            Assert.Equal("", Pass(meter, 900));
        }
        Assert.Equal("Codex 1", Pass(meter, 3600));
        Assert.Equal("", Pass(meter, 6 * 3600));
        signIn = "b";
        Assert.Equal("Codex 1", Pass(meter, 60));
        Assert.Equal("", Pass(meter, 3600));
    }

    [Fact]
    public void A_reset_is_asked_about_once_and_only_when_something_comes_back()
    {
        var meter = Create();
        meter.Show([Service.Claude]);
        reset = now + 3600;
        Pass(meter, 60);
        Assert.Equal("", Pass(meter, 3500));
        left = 100;
        Assert.Equal("Claude 1, а 1, б 1", Pass(meter, 600));
        reset = now + 3600;
        meter.RefreshNow();
        Assert.Equal("", Pass(meter, 6 * 3600)); // It is full already.
    }

    [Fact]
    public void A_failure_is_tried_again_a_few_times()
    {
        var meter = Create();
        meter.Show([Service.Claude]);
        Pass(meter, 60);
        state = ReadingState.Error;
        meter.RefreshNow();
        Assert.Equal("Claude 3", Pass(meter, 6 * 3600));
        state = ReadingState.Ok;
        meter.RefreshNow();
        Assert.Equal("", Pass(meter, 3600));
    }

    [Theory]
    [InlineData(false)] // Switched off by the person.
    [InlineData(true)] // The network is paid by traffic.
    public void Nobody_is_asked_when_it_is_off_but_the_button_works(bool network)
    {
        var meter = Create();
        Pass(meter, 600);
        ages[(Service.Claude, "")] = ages[(Service.Antigravity, "")] = 5;
        if (network) counted = true;
        else meter.Watch(false);
        Pass(meter, 60);
        looks = 0;
        reset = now + 600;
        Assert.Equal("", Pass(meter, 12 * 3600));
        Assert.Equal(0, looks);
        Assert.Equal((network ? Hold.Metered : Hold.Off, network), (meter.Held, meter.UntilNextTick != null));
        Assert.Equal((90, "Данные 12 ч назад"), (meter.Model[Service.Claude].Now.Weekly, meter.TextOf(Service.Claude, "").Note));
        Assert.Contains("клик — спросить", meter.Footer);
        asked.Clear();
        meter.RefreshNow();
        meter.RefreshOthers();
        Assert.Equal(5, asked.Values.Sum());
        Assert.Equal("", meter.TextOf(Service.Claude, "").Note);
        Assert.Equal("", Pass(meter, 3600));

        counted = false;
        meter.Watch(true);
        Assert.Equal("Antigravity 1, Claude 1", Pass(meter, 60)); // They work.
    }

    [Fact]
    public void Off_from_the_start_nothing_is_asked_and_the_last_numbers_are_shown()
    {
        var folder = Directory.CreateTempSubdirectory("limits meter ").FullName;
        try
        {
            var path = Path.Combine(folder, "limits.json");
            var first = Create();
            Pass(first, 60);
            Assert.True(new LimitsFile(path, first).Save());
            now += 7200;
            asked.Clear();
            var meter = Create();
            meter.Watch(false);
            meter.Restore(new LimitsFile(path, meter).Load(accounts));
            Assert.Equal((90, 90, "Данные 2 ч назад"), (meter.Model[Service.Codex].Now.Weekly, meter.LimitsOf(accounts[3])!.Shown.Now.Short, meter.TextOf(Service.Codex, "").Note));
            Assert.Equal("", Pass(meter, 3600));
            File.WriteAllText(path, "{\"format\":1,\"services\":[null,{\"service\":\"codex\",\"main\":true,\"windows\":[null],\"measured_utc\":\"x\"}]}");
            Assert.Empty(new LimitsFile(path, meter).Load(accounts));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Numbers_that_are_ready_start_nobody()
    {
        var meter = Create();
        meter.Show([Service.Claude]);
        Pass(meter, 60);
        ages[(Service.Claude, "")] = 5;
        for (var i = 0; i < 60; i++)
        {
            ready[(Service.Claude, "")] = new(80, now + 400000, 70 - i, now + 9000, now, ReadingState.Ok) { Shared = true };
            Assert.Equal("", Pass(meter, 60));
        }
        Assert.Equal((11, true), (meter.Model[Service.Claude].Now.Short, meter.FromBoard));
        ages.Clear();
        ready.Clear();
        Pass(meter, 600);
        Assert.Equal("", Pass(meter, 8000)); // An old number of the board is no reason to ask.
    }

    [Fact]
    public async Task A_service_that_is_off_is_not_asked_and_comes_back_at_once()
    {
        long now = 1_800_000_000;
        var asked = new List<string>();
        TaskCompletionSource? hold = null;
        var meter = new Meter(false, () => now, async services =>
        {
            asked.Add(string.Join("+", services));
            if (hold != null) await hold.Task;
            return services.ToDictionary(service => service, _ => new Reading(50, now + 90000, 50, now + 9000, State: ReadingState.Ok));
        }, () => Task.FromResult(new Dictionary<Service, long> { [Service.Codex] = 0 }));
        meter.Show([Service.Claude]);
        Assert.Empty(asked); // Nothing new has been switched on.
        meter.Tick();
        Assert.Equal(["Claude"], asked);
        Assert.False(meter.Model[Service.Codex].Working(now)); // It works, but nobody wants to know.
        Assert.Equal((null, 50), (meter.Model[Service.Codex].Now.Weekly, meter.Model[Service.Claude].Now.Weekly));
        meter.Show([Service.Codex, Service.Claude]);
        Assert.Equal(["Claude", "Codex"], asked);
        Assert.Equal(50, meter.Model[Service.Codex].Now.Weekly);

        // Switched on while the question about the other one is still on its way.
        meter.Show([Service.Codex]);
        hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        meter.RefreshNow();
        meter.Show([Service.Codex, Service.Antigravity]);
        Assert.Equal("Codex", asked[^1]);
        var (waiting, answered) = (hold, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        hold = null;
        meter.ReadingsChanged += () => { if (asked.Count == 4) answered.TrySetResult(); };
        waiting.SetResult();
        await answered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("Antigravity", asked[^1]);
    }
}
