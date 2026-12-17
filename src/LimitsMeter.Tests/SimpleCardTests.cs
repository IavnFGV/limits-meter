using LimitsMeter.App;
using LimitsMeter.Core;

namespace LimitsMeter.Tests;

public sealed class SimpleCardTests
{
    [Theory]
    [InlineData(0, "скоро")]
    [InlineData(1, "1м")]
    [InlineData(4920, "1ч 22м")]
    [InlineData(273600, "3д 4ч")]
    public void Countdown_stays_short(long seconds, string expected)
    {
        const long now = 1_800_000_000;
        Assert.Equal(expected, SimpleCard.Duration(now + seconds, now));
    }

    [Fact]
    public void Exhausted_quota_is_zero_not_missing_and_shows_its_own_reset()
    {
        const long now = 1_800_000_000;
        var limits = new LimitModel();
        limits.Accept(new Dictionary<Service, Reading>
        {
            [Service.Codex] = new(72, now + 273600, 0, now + 4920, State: ReadingState.Ok),
            [Service.Claude] = new(State: ReadingState.Missing),
        }, now);
        var codex = SimpleCard.For("Codex", limits[Service.Codex], now);
        Assert.Equal(("72%", "↓ 3д 4ч"), (codex.Week.Percent, codex.Week.Reset));
        Assert.Equal(("0%", "↓ 1ч 22м", "5 часов исчерпаны"), (codex.Short.Percent, codex.Short.Reset, codex.Status));
        Assert.Equal(0d, codex.Short.AtReset);
        Assert.Equal("—", SimpleCard.For("Claude", limits[Service.Claude], now).Short.Percent);
    }
}
