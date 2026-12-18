namespace LimitsMeter.Core;

public enum HistoryPeriod { Weekly, Short }
public enum HistoryRange { Recent, All }

public readonly record struct HistoryPoint(double At, double Left, bool BreakBefore = false);

/// <summary>One selected view, with geometry reduced to the resolution of the chart.</summary>
public sealed class HistoryPlot
{
    private readonly record struct Sample(long At, double Left, long? Reset);

    private HistoryPlot() { }

    public long Start { get; private set; }
    public long End { get; private set; }
    public HistoryPoint? First { get; private set; }
    public HistoryPoint? Last { get; private set; }
    public double? Minimum { get; private set; }
    public int Count { get; private set; }
    public bool MixedAccounts { get; private set; }
    public IReadOnlyList<HistoryPoint> Recorded { get; private set; } = [];
    public IReadOnlyList<HistoryPoint> Even { get; private set; } = [];
    public IReadOnlyList<HistoryPoint> Forecast { get; private set; } = [];

    public static HistoryPlot Build(IReadOnlyList<HistorySample> rows, HistoryPeriod period, HistoryRange range, long now, int columns)
    {
        var plot = new HistoryPlot();
        var weekly = period == HistoryPeriod.Weekly;
        var length = weekly ? LimitModel.Week : LimitModel.FiveHours;
        var recent = now - (weekly ? LimitModel.Week : 86400);
        var begin = range == HistoryRange.All ? 0 : History.LowerBound(rows, recent);
        var end = History.LowerBound(rows, now + 1);
        Sample? first = null, last = null;
        string? firstAccount = null;
        for (var i = begin; i < end && !plot.MixedAccounts; i++)
        {
            if (Take(rows[i]) is not { } sample) continue;
            if (first == null) (first, firstAccount) = (sample, rows[i].Reading.Account);
            else plot.MixedAccounts = rows[i].Reading.Account != firstAccount;
        }
        for (var i = end - 1; i >= begin && last == null; i--) last = Take(rows[i]);

        plot.Start = range == HistoryRange.All ? first?.At ?? recent : recent;
        plot.End = Math.Max(plot.MixedAccounts ? now : last?.Reset ?? now, now);
        if (plot.End - plot.Start < 60) plot.End = plot.Start + 60;
        if (first == null || last == null) return plot;

        var recorded = new Envelope(plot.Start, plot.End, columns);
        var even = new Envelope(plot.Start, plot.End, columns);
        Sample? previous = null;
        var paceStart = first.Value;
        // The announced reset moves slightly between readings; use the last known deadline for that window.
        var evenStart = first.Value.At;
        long? evenReset = null;
        for (var i = begin; i < end; i++)
        {
            if (Take(rows[i]) is not { } sample) continue;
            plot.Count++;
            var point = new HistoryPoint(sample.At, sample.Left);
            plot.First ??= point;
            plot.Last = point;
            plot.Minimum = Math.Min(plot.Minimum ?? sample.Left, sample.Left);
            // An overview compares snapshots, not the consumption or reset of an imaginary shared quota.
            if (plot.MixedAccounts)
            {
                recorded.Add(point);
                continue;
            }
            if (previous is { } before && (History.Later(evenReset ?? before.Reset, sample.Reset)
                || sample.At >= (evenReset ?? before.Reset) || sample.Left > before.Left || sample.At - before.At >= length))
            {
                var previousReset = evenReset ?? before.Reset;
                var known = previousReset is { } at && at > before.At && at <= sample.At;
                var jumpAt = known ? previousReset!.Value : sample.At;
                if (known)
                {
                    recorded.Add(new(jumpAt, before.Left));
                    recorded.Add(new(jumpAt, 100));
                    // Across more than a full window we have no idea when the other resets happened.
                    if (sample.At - jumpAt >= length || sample.Reset > jumpAt + length + LimitModel.Jitter)
                        point = point with { BreakBefore = true };
                }
                else if (sample.At - before.At >= length) point = point with { BreakBefore = true };
                else recorded.Add(new(jumpAt, before.Left));
                FinishEven(jumpAt);
                evenStart = point.BreakBefore ? sample.At : jumpAt;
                evenReset = null;
                paceStart = sample;
            }
            recorded.Add(point);
            previous = sample;
            evenReset = sample.Reset ?? evenReset;
        }

        plot.Recorded = recorded.Finish();
        if (!plot.MixedAccounts)
        {
            FinishEven(last.Value.At, forecast: true);
            plot.Even = even.Finish();
            plot.Forecast = Project(paceStart, last.Value);
        }
        return plot;

        Sample? Take(HistorySample row)
        {
            var reading = row.Reading;
            var left = weekly ? reading.Weekly : reading.Short;
            if (left is not { } value) return null;
            var reset = weekly ? reading.WeeklyReset : reading.ShortReset;
            return new(row.At, value, reset > row.At && reset <= row.At + length + LimitModel.Jitter ? reset : null);
        }

        void FinishEven(long at, bool forecast = false)
        {
            if (evenReset is not { } reset) return;
            var from = Math.Max(plot.Start, evenStart);
            var to = Math.Min(reset, forecast ? plot.End : at);
            if (to <= from) return;
            var startOfCycle = reset - length;
            even.Add(new(from, Math.Min(100, 100.0 * (reset - from) / length), BreakBefore: true));
            if (startOfCycle > from && startOfCycle < to) even.Add(new(startOfCycle, 100));
            even.Add(new(to, Math.Min(100, 100.0 * (reset - to) / length)));
        }
    }

    private static HistoryPoint[] Project(Sample start, Sample last)
    {
        if (last.Reset is not { } reset) return [];
        var elapsed = last.At - start.At;
        var spent = start.Left - last.Left;
        if (elapsed < LimitModel.Shortest || spent < 1) return [];
        var perSecond = spent / elapsed;
        var runOut = last.At + last.Left / perSecond;
        var from = new HistoryPoint(last.At, last.Left);
        var to = new HistoryPoint(reset, Math.Max(0, last.Left - perSecond * (reset - last.At)));
        return runOut > last.At && runOut < reset ? [from, new(runOut, 0), to] : [from, to];
    }

    /// <summary>First, last and both extremes in each horizontal pixel, in original order.</summary>
    private sealed class Envelope(long start, long end, int columns)
    {
        private readonly int width = Math.Clamp(columns, 1, 8192);
        private readonly List<HistoryPoint> points = [];
        private readonly (int Order, HistoryPoint Point)[] extrema = new (int, HistoryPoint)[4];
        private int bucket = -1, order;
        private bool startsNewSegment;

        public void Add(HistoryPoint point)
        {
            var x = Math.Clamp((int)((point.At - start) * width / (end - start)), 0, width - 1);
            if (x != bucket)
            {
                Flush();
                bucket = x;
                startsNewSegment = point.BreakBefore;
                order = 0;
                Array.Fill(extrema, (0, point));
                return;
            }
            order++;
            var item = (order, point);
            if (point.Left < extrema[1].Point.Left) extrema[1] = item;
            if (point.Left > extrema[2].Point.Left) extrema[2] = item;
            extrema[3] = item;
        }

        public IReadOnlyList<HistoryPoint> Finish()
        {
            Flush();
            return points;
        }

        private void Flush()
        {
            if (bucket < 0) return;
            // Equal X coordinates are intentional, e.g. the vertical stroke on a refill.
            Array.Sort(extrema, static (a, b) => a.Order.CompareTo(b.Order));
            var lastOrder = -1;
            foreach (var item in extrema)
            {
                if (item.Order == lastOrder) continue;
                // A break inside one bucket has subpixel width and can otherwise erase narrow resets.
                points.Add(item.Point with { BreakBefore = lastOrder < 0 && startsNewSegment });
                lastOrder = item.Order;
            }
        }
    }
}
