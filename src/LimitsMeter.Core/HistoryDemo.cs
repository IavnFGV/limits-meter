namespace LimitsMeter.Core;

/// <summary>Fictional series of every service; never reads from or writes to the app data folder.</summary>
public static class HistoryDemo
{
    public static History Create(long now)
    {
        const long step = 1200;
        var history = new History(null, now);
        // Give the latest window a few different readings regardless of the launch time.
        var weekReset = now + LimitModel.Week / 4;
        var shortReset = now + LimitModel.FiveHours / 4;
        var random = new Random(87);
        var weekly = new double[LimitModel.Services.Count];
        var shorter = new double[LimitModel.Services.Count];
        for (var at = now - 23 * 86400; at <= now; at += step)
        {
            var weekEnd = weekReset - (weekReset - at - 1) / LimitModel.Week * LimitModel.Week;
            var shortEnd = shortReset - (shortReset - at - 1) / LimitModel.FiveHours * LimitModel.FiveHours;
            foreach (var service in LimitModel.Services)
            {
                var i = (int)service;
                if (weekEnd - at > LimitModel.Week - step || at == now - 23 * 86400) weekly[i] = 100;
                if (shortEnd - at > LimitModel.FiveHours - step || at == now - 23 * 86400) shorter[i] = 100;
                var phase = Math.Sin((at - now) / 4700.0 + i);
                var spent = Math.Max(0, 3.2 * phase + random.NextDouble() * 3 + i * 1.5);
                weekly[i] = Math.Max(0, weekly[i] - spent * (.052 + i * .013));
                shorter[i] = Math.Max(0, shorter[i] - spent * (1.3 + i * .28));
                history.Add(service, new(Math.Round(weekly[i], 1), weekEnd, Math.Round(shorter[i], 1), shortEnd, State: ReadingState.Ok), at);
            }
        }
        return history;
    }
}
