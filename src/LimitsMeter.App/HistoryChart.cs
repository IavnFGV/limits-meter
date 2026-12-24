using System.Globalization;
using System.Windows;
using System.Windows.Media;
using LimitsMeter.Core;

namespace LimitsMeter.App;

internal sealed class HistoryPalette
{
    private HistoryPalette(bool paper, params uint[] colors)
    {
        IsPaper = paper;
        var brushes = colors.Select(color =>
        {
            var brush = new SolidColorBrush(Color.FromArgb((byte)(color >> 24), (byte)(color >> 16), (byte)(color >> 8), (byte)color));
            brush.Freeze();
            return brush;
        }).ToArray();
        (Background, Surface, Ink, Muted, Line, Selected, Trace, Even, Forecast, Minor, Mark)
            = (brushes[0], brushes[1], brushes[2], brushes[3], brushes[4], brushes[5], brushes[6], brushes[7], brushes[8], brushes[9], brushes[10]);
        Series = brushes[11..];
    }

    public bool IsPaper { get; }
    public Brush Background { get; }
    public Brush Surface { get; }
    public Brush Ink { get; }
    public Brush Muted { get; }
    public Brush Line { get; }
    public Brush Selected { get; }
    public Brush Trace { get; }
    public Brush Even { get; }
    public Brush Forecast { get; }
    public Brush Minor { get; }
    public Brush Mark { get; }
    /// <summary>Lines of several models. The order keeps neighbours apart also for colorblind people.</summary>
    public IReadOnlyList<Brush> Series { get; }

    public static HistoryPalette Dark { get; } = new(false,
        0xff131820, 0xff171e28, 0xffeef3fa, 0xffa8b7c8, 0xff344354, 0xff334559, 0xff6ee2e1, 0xffa1aabe, 0xffedb474, 0xff242e3a, 0xff516477,
        0xff338ced, 0xffe76624, 0xff00a888, 0xffd28e05, 0xffe24d8b, 0xff0aac23, 0xff9887ef, 0xffeb6263);
    public static HistoryPalette Paper { get; } = new(true,
        0xffe6d1a9, 0xfff6e8c9, 0xff30271f, 0xff5d503e, 0xffbb9e7b, 0xfff7e7c7, 0xff913c34, 0xff676344, 0xff4c5d82, 0xffe7d4b0, 0xffb69771,
        0xff1b64be, 0xffc8501a, 0xff007d60, 0xff946400, 0xffc2407a, 0xff2f7d1f, 0xff6a4ce2, 0xffc62f30);
}

/// <summary>OnRender only composites the frozen drawing. Sample, selection or resize events rebuild it.</summary>
internal sealed class HistoryChart : FrameworkElement
{
    internal static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    private DrawingGroup? drawing;
    private const double LeftMargin = 56, RightMargin = 25;

    public int Columns => (int)Math.Ceiling(Math.Max(1, ActualWidth - LeftMargin - RightMargin) * VisualTreeHelper.GetDpi(this).DpiScaleX);

    public void Rebuild(HistoryPlot plot, HistoryPalette color)
    {
        var bounds = new Rect(LeftMargin, 27, Math.Max(1, ActualWidth - LeftMargin - RightMargin), Math.Max(1, ActualHeight - 60));
        var ppi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var face = new Typeface(color.IsPaper ? "Consolas" : "Segoe UI");
        var grid = Stroke(color.Line, .75);
        var minor = Stroke(color.Minor, .7);
        var mark = Stroke(color.Mark, 1, [2, 4]);
        var trace = Stroke(color.Trace, 2.2);
        var newDrawing = new DrawingGroup();
        using (var dc = newDrawing.Open())
        {
            dc.DrawRectangle(color.Surface, null, new Rect(0, 0, ActualWidth, ActualHeight));
            if (color.IsPaper)
            {
                for (var y = bounds.Top; y < bounds.Bottom; y += bounds.Height / Math.Max(1, Math.Ceiling(bounds.Height / 12)))
                    dc.DrawLine(minor, new Point(bounds.Left, y), new Point(bounds.Right, y));
                for (var x = bounds.Left; x < bounds.Right; x += 13)
                    dc.DrawLine(minor, new Point(x, bounds.Top), new Point(x, bounds.Bottom));
            }
            for (var level = 0; level <= 100; level += 25)
            {
                var y = Y(level);
                dc.DrawLine(grid, new Point(bounds.Left, y), new Point(bounds.Right, y));
                var label = Text($"{level}%", color.Muted);
                dc.DrawText(label, new Point(bounds.Left - label.Width - 9, y - label.Height / 2));
            }

            var ticks = Math.Clamp((int)(bounds.Width / 95), 2, 9);
            var span = plot.End - plot.Start;
            var dateFormat = span <= 86400 ? "HH:mm" : span <= 10 * 86400 ? "dd.MM HH:mm" : span < 270 * 86400 ? "dd.MM" : "dd.MM.yy";
            for (var tick = 0; tick <= ticks; tick++)
            {
                var at = plot.Start + tick * span / ticks;
                var x = X(at);
                dc.DrawLine(grid, new Point(x, bounds.Top), new Point(x, bounds.Bottom));
                var label = Text(DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.ToString(dateFormat, Russian), color.Muted);
                dc.DrawText(label, new Point(Math.Clamp(x - label.Width / 2, 0, Math.Max(0, ActualWidth - label.Width)), bounds.Bottom + 9));
            }

            if (plot.Last is { } last)
            {
                var cursor = X(last.At);
                dc.PushClip(new RectangleGeometry(new Rect(bounds.Left - 1, bounds.Top - 1.5, bounds.Width + 2, bounds.Height + 3)));
                dc.DrawLine(mark, new Point(cursor, bounds.Top), new Point(cursor, bounds.Bottom));
                DrawSeries(dc, plot.Even, Stroke(color.Even, 1.5, [1, 3]));
                DrawSeries(dc, plot.Forecast, Stroke(color.Forecast, 1.8, [3, 3]));
                if (plot.MixedAccounts)
                    foreach (var point in plot.Recorded)
                        dc.DrawEllipse(color.Trace, null, new Point(X(point.At), Y(point.Left)), 1.8, 1.8);
                else DrawSeries(dc, plot.Recorded, trace);
                dc.Pop();
                dc.DrawEllipse(color.Trace, Stroke(color.Surface, 1.4), new Point(cursor, Y(last.Left)), 4.5, 4.5);
            }
            else
            {
                var label = Text("Нет записей", color.Muted, 16);
                var center = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
                dc.DrawRoundedRectangle(color.Surface, grid, new Rect(center.X - label.Width / 2 - 13, center.Y - label.Height / 2 - 6,
                    label.Width + 26, label.Height + 12), 5, 5);
                dc.DrawText(label, new Point(center.X - label.Width / 2, center.Y - label.Height / 2));
            }
        }
        newDrawing.Freeze();
        drawing = newDrawing;
        InvalidateVisual();

        double X(double at) => bounds.Left + bounds.Width * (at - plot.Start) / (plot.End - plot.Start);
        double Y(double left) => bounds.Bottom - left * bounds.Height / 100;
        FormattedText Text(string text, Brush brush, int size = 12) => new(text, Russian, FlowDirection.LeftToRight, face, size, brush, ppi);

        void DrawSeries(DrawingContext dc, IReadOnlyList<HistoryPoint> points, Pen pen)
        {
            if (points.Count < 2) return;
            var geometry = new StreamGeometry();
            using (var line = geometry.Open())
            {
                for (var i = 0; i < points.Count; i++)
                {
                    var point = points[i];
                    var xy = new Point(X(point.At), Y(point.Left));
                    if (i == 0 || point.BreakBefore) line.BeginFigure(xy, false, false);
                    else line.LineTo(xy, true, true);
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null, pen, geometry);
        }
    }

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        if (drawing != null) context.DrawDrawing(drawing);
    }

    internal static Pen Stroke(Brush brush, double width, double[]? dash = null)
    {
        var pen = new Pen(brush, width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (dash != null) pen.DashStyle = new DashStyle(dash, 0);
        pen.Freeze();
        return pen;
    }
}
