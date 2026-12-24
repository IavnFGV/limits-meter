using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace LimitsMeter.App;

/// <param name="Steps">The price from each of these days on, the oldest first.</param>
internal sealed record PriceLine(string Model, Brush Brush, IReadOnlyList<(DateOnly From, double Value)> Steps)
{
    public double? On(DateOnly day) => Steps.LastOrDefault(step => step.From <= day) is { From: var from, Value: var value } && from != default ? value : null;
}

/// <summary>Prices hold until the next change, so the lines are steps and not slopes.</summary>
internal sealed class PriceChart : FrameworkElement
{
    private const double LeftMargin = 56, RightMargin = 25, Lane = 3;
    private DrawingGroup? drawing;
    private Pen? cursor;
    private Rect bounds;
    private DateOnly first, last;
    private DateOnly? pointed;

    /// <summary>The day under the mouse, null when it has left.</summary>
    public event Action<DateOnly?>? Pointed;

    public void Rebuild(IReadOnlyList<PriceLine> lines, DateOnly from, DateOnly to, string? strong, HistoryPalette color)
    {
        (first, last) = (from < to ? from : to.AddDays(-30), to);
        bounds = new Rect(LeftMargin, 27, Math.Max(1, ActualWidth - LeftMargin - RightMargin), Math.Max(1, ActualHeight - 60));
        cursor = HistoryChart.Stroke(color.Muted, 1);
        var ppi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var face = new Typeface(color.IsPaper ? "Consolas" : "Segoe UI");
        var grid = HistoryChart.Stroke(color.Line, .75);
        var step = NiceStep(lines.SelectMany(line => line.Steps).Select(item => item.Value).DefaultIfEmpty(1).Max());
        var top = step * 4;
        var fresh = new DrawingGroup();
        using (var dc = fresh.Open())
        {
            dc.DrawRectangle(color.Surface, null, new Rect(0, 0, ActualWidth, ActualHeight));
            for (var level = 0; level <= 4; level++)
            {
                var y = Y(level * step);
                dc.DrawLine(grid, new(bounds.Left, y), new(bounds.Right, y));
                var label = Text(Money(level * step));
                dc.DrawText(label, new(bounds.Left - label.Width - 9, y - label.Height / 2));
            }
            var days = last.DayNumber - first.DayNumber;
            var ticks = Math.Clamp(Math.Min((int)(bounds.Width / 95), days), 1, 9);
            for (var tick = 0; tick <= ticks; tick++)
            {
                var day = first.AddDays(tick * days / ticks);
                var label = Text(day.ToString(days < 270 ? "dd.MM" : "dd.MM.yy", HistoryChart.Russian));
                dc.DrawText(label, new(Math.Clamp(X(day) - label.Width / 2, 0, Math.Max(0, ActualWidth - label.Width)), bounds.Bottom + 9));
            }
            if (lines.Count == 0)
            {
                var label = Text("Отметьте модели справа");
                dc.DrawText(label, new(bounds.Left + (bounds.Width - label.Width) / 2, bounds.Top + (bounds.Height - label.Height) / 2));
            }
            foreach (var line in lines.OrderBy(line => line.Model == strong)) Draw(dc, line);
        }
        fresh.Freeze();
        drawing = fresh;
        InvalidateVisual();

        double Y(double value) => bounds.Bottom - value * bounds.Height / top;
        FormattedText Text(string text) => new(text, HistoryChart.Russian, FlowDirection.LeftToRight, face, 12, color.Muted, ppi);

        void Draw(DrawingContext dc, PriceLine line)
        {
            var changes = lines.SelectMany(other => other.Steps).Select(item => item.From).Append(first)
                .Where(day => day >= first && day <= last && line.On(day) != null).Distinct().Order().ToArray();
            if (changes.Length == 0) return;
            var figure = new StreamGeometry();
            using (var path = figure.Open())
            {
                for (var i = 0; i < changes.Length; i++)
                {
                    var y = Place(changes[i]);
                    if (i == 0) path.BeginFigure(new(X(changes[i]), y), false, false);
                    else path.LineTo(new(X(changes[i]), y), true, true);
                    path.LineTo(new(X(i + 1 < changes.Length ? changes[i + 1] : last), y), true, true);
                }
            }
            figure.Freeze();
            dc.DrawGeometry(null, HistoryChart.Stroke(line.Brush, line.Model == strong ? 4 : 2), figure);
            var ring = HistoryChart.Stroke(color.Surface, 2);
            foreach (var (from, _) in line.Steps.Where(item => item.From >= first && item.From <= last))
                dc.DrawEllipse(line.Brush, ring, new(X(from), Place(from)), 4.5, 4.5);

            // Models of the same price would hide one another: each takes its own lane.
            double Place(DateOnly day)
            {
                var value = line.On(day)!.Value;
                return Y(value) - Lane * lines.TakeWhile(other => other != line).Count(other => other.On(day) == value);
            }
        }
    }

    private double X(DateOnly day) => bounds.Left + bounds.Width * (day.DayNumber - first.DayNumber) / (last.DayNumber - first.DayNumber);

    /// <summary>Four such steps hold the highest price.</summary>
    internal static double NiceStep(double highest)
    {
        var least = Math.Max(highest, .001) / 4;
        var power = Math.Pow(10, Math.Floor(Math.Log10(least)));
        return new[] { 1, 1.5, 2, 2.5, 5, 10 }.Select(step => step * power).First(step => step >= least * .999999);
    }

    internal static string Money(double dollars) => "$" + dollars.ToString(dollars == Math.Floor(dollars) ? "N0" : "#,0.00##", HistoryChart.Russian);

    protected override void OnMouseMove(MouseEventArgs e) => Point(e.GetPosition(this).X);
    protected override void OnMouseLeave(MouseEventArgs e) => Point(null);

    private void Point(double? x)
    {
        if (drawing == null) return;
        DateOnly? day = x is { } at ? first.AddDays((int)Math.Round(Math.Clamp((at - bounds.Left) / bounds.Width, 0, 1) * (last.DayNumber - first.DayNumber))) : null;
        if (day == pointed) return;
        pointed = day;
        InvalidateVisual();
        Pointed?.Invoke(day);
    }

    protected override void OnRender(DrawingContext context)
    {
        if (drawing == null) return;
        context.DrawDrawing(drawing);
        if (pointed is { } day) context.DrawLine(cursor, new(X(day), bounds.Top), new(X(day), bounds.Bottom));
    }
}
