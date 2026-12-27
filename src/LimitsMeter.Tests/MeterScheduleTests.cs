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

    /// <summary>One service works: the others are not started every minute because of it.</summary>
    [Fact]
    public void Only_the_service_that_works_is_asked_every_minute()
    {
        long now = 1_800_000_000;
        var asked = new Dictionary<Service, int>();
        var ages = new Dictionary<Service, long> { [Service.Claude] = 0 };
        var left = 90.0;
        var meter = new Meter(false, () => now, services =>
        {
            foreach (var service in services) asked[service] = asked.GetValueOrDefault(service) + 1;
            return Task.FromResult(services.ToDictionary(service => service, service => new Reading(50, now + 90000, service == Service.Claude ? left : 50, now + 9000, State: ReadingState.Ok)));
        }, () => Task.FromResult(new Dictionary<Service, long>(ages)));

        Pass(20);
        asked.Clear();
        for (var i = 0; i < 10; i++) { left--; Pass(1); }
        Assert.Equal((0, 10, 1), Asked()); // Codex rests: the next question is hours away.
        for (var i = 0; i < 10; i++) { left--; Pass(1); }
        Assert.Equal(1, meter.Model[Service.Claude].Pace(now)!.Value, 1); // The spending is measured as before.
        Assert.False(meter.Model[Service.Codex].Failed); // Not asked is not a failure.
        Assert.Null(meter.Model[Service.Codex].Pace(now));

        // Somebody begins to work in Antigravity: it is noticed in half a minute.
        ages[Service.Antigravity] = 0;
        asked.Clear();
        Pass(10);
        Assert.InRange(asked[Service.Antigravity], 10, 11);
        Assert.Equal(0, asked.GetValueOrDefault(Service.Codex));
        Assert.Equal(60, meter.Model.IntervalOf(Service.Antigravity));

        // And stops: rare again, although Claude goes on.
        ages.Remove(Service.Antigravity);
        Pass(20);
        asked.Clear();
        Pass(10);
        Assert.Equal((0, 10, 1), Asked());

        (int, int, int) Asked() => (asked.GetValueOrDefault(Service.Codex), asked.GetValueOrDefault(Service.Claude), asked.GetValueOrDefault(Service.Antigravity));
        void Pass(int minutes)
        {
            for (var end = now + minutes * 60; now < end; now++) meter.Tick();
        }
    }

    /// <summary>A start of codex reads about 20 MB, so at rest it is asked only when something may have changed.</summary>
    [Fact]
    public void Resting_codex_is_asked_rarely_and_working_codex_at_once()
    {
        long now = 1_800_000_000;
        var asked = 0;
        var state = ReadingState.Ok;
        var signIn = "a";
        var reset = now + 5 * 3600;
        var ages = new Dictionary<Service, long>();
        var meter = new Meter(false, () => now, _ =>
        {
            asked++;
            return Task.FromResult(new Dictionary<Service, Reading> { [Service.Codex] = new(50, now + 400000, 50, reset, now, state) });
        }, () => Task.FromResult(new Dictionary<Service, long>(ages)), signIn: _ => signIn);
        meter.Show([Service.Codex]);
        Assert.Equal(1, Pass(60));
        Assert.Equal(0, Pass(3 * 3600 - 120));
        Assert.Null(meter.Model[Service.Codex].Age(now)); // Rare, but not old.
        Assert.Equal(1, Pass(120));

        ages[Service.Codex] = 0;
        Assert.InRange(Pass(60), 1, 2); // Noticed in half a minute.
        Assert.InRange(Pass(600), 10, 10);
        Assert.True(meter.CodexWorks);
        ages.Clear();
        Assert.InRange(Pass(60), 0, 1);
        Assert.False(meter.CodexWorks);
        Assert.Equal(0, Pass(1200));

        now = reset - 10; // The computer slept, for example.
        meter.Tick();
        Pass(5);
        reset += 5 * 3600;
        Assert.Equal(1, Pass(600));
        signIn = "b"; // Somebody else: his numbers are not waited for for hours.
        Assert.Equal(1, Pass(60));
        meter.RefreshNow(); // The person asks.
        Assert.Equal(2, asked);

        state = ReadingState.Error;
        meter.RefreshNow();
        Assert.Equal(3, Pass(3600)); // A few more tries, and then again rarely.

        int Pass(int seconds)
        {
            asked = 0;
            for (var end = now + seconds; now < end; now++) meter.Tick();
            return asked;
        }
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
        Assert.Equal(["Claude", "Codex+Claude"], asked);
        Assert.Equal(50, meter.Model[Service.Codex].Now.Weekly);

        // Switched on while the question about the other one is still on its way.
        meter.Show([Service.Codex]);
        hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        meter.RefreshNow();
        meter.Show([Service.Codex, Service.Claude]);
        Assert.Equal("Codex", asked[^1]);
        var (waiting, answered) = (hold, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        hold = null;
        meter.ReadingsChanged += () => { if (asked.Count == 4) answered.TrySetResult(); };
        waiting.SetResult();
        await answered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("Codex+Claude", asked[^1]);
    }
}
