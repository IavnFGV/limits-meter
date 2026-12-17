using LimitsMeter.Core;

namespace LimitsMeter.Tests;

public sealed class MeterScheduleTests
{
    [Fact]
    public void Demo_does_not_need_a_background_tick()
    {
        var meter = new Meter(true, () => 1_800_000_000, () => throw new InvalidOperationException(), () => throw new InvalidOperationException());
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
        var meter = new Meter(false, () => now, () =>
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
}
