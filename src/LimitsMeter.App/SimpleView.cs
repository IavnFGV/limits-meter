using System.Globalization;
using System.Windows;
using System.Windows.Media;
using LimitsMeter.Core;

namespace LimitsMeter.App;

/// <summary>Static rows, one for each chosen account and two for Antigravity with its two groups of limits, in the B+ layout, used by either the desktop widget or the peek window.</summary>
internal sealed class SimpleView(double dpi = 1) : DrawingVisual
{
    public const int Width = 312;
    public const double Row = 61.5;
    private const double MinWidth = 290, Padding = 13, ColumnGap = 16, BarHeight = 7;
    private static readonly FontFamily Family = new("Segoe UI");
    private static readonly Typeface Plain = new(Family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
        Bold = new(Family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Brush Plate = Palette.Solid(25, 35, 49), Track = Palette.Solid(57, 71, 89),
        Ink = Palette.Solid(243, 247, 252), Muted = Palette.Solid(185, 202, 221), Good = Palette.Solid(165, 226, 198),
        Amber = Palette.Solid(255, 207, 123), Alarm = Palette.Solid(255, 155, 151), Shade = Palette.Solid(25, 35, 49, 182);
    private static readonly Pen Border = Line(Palette.Solid(58, 76, 96), 1), Rule = Line(Palette.Solid(51, 67, 87), 1),
        EvenMark = Line(Brushes.White, 1, new DashStyle([2.4, 1.6], 0)), EvenShade = Line(Shade, 2),
        Forecast = Line(Amber, 1.2);

    private ((SimpleCard Card, Color Color, Service Service)[] Rows, Rect Bounds, double Dpi)? drawn;

    public static int Height(int rows) => (int)Math.Ceiling(rows * Row);

    public static int Height(Settings settings) => Height(Order(settings).Length);

    /// <summary>Top to bottom: here Claude is the first. Other: the second group of Antigravity.</summary>
    public static (Account Account, bool Other)[] Order(Settings settings)
    {
        var services = settings.Shown().OrderBy(service => service switch { Service.Claude => 0, Service.Codex => 1, _ => 2 }).ToArray();
        var accounts = services.SelectMany(settings.AccountsOf).Where(account => account.Quick).ToArray();
        if (accounts.Length == 0) accounts = [.. services.Select(settings.CardOf)]; // An empty window would look broken.
        return [.. accounts.SelectMany(account => account.Service == Service.Antigravity ? new[] { (account, false), (account, true) } : [(account, false)])];
    }

    public void Write(Meter meter, Settings settings) => Write(meter, settings, new Rect(0, 0, Width, Height(settings)), dpi);

    /// <summary>Bounds are in the same logical coordinates as the host's other drawing visuals.</summary>
    public void Write(Meter meter, Settings settings, Rect bounds, double pixelsPerDip)
    {
        var now = meter.Now;
        var rows = Order(settings).Select(row => (Card: SimpleCard.For(
                settings.RowOf(row.Account) + (row.Account.Service == Service.Antigravity ? $" · {(row.Other ? LimitModel.OtherGroup : LimitModel.OwnGroup)}" : ""),
                (meter.LimitsOf(row.Account) ?? meter.Model.Of(row.Account.Service)).GroupOf(row.Other), now),
            Color: Settings.ColorOf(settings.Of(row.Account.Service).Color) ?? Colors.White, row.Account.Service)).ToArray();
        if (drawn is { } old && old.Bounds == bounds && old.Dpi == pixelsPerDip && old.Rows.SequenceEqual(rows)) return;

        using var canvas = RenderOpen();
        drawn = (rows, bounds, pixelsPerDip);
        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0) return;
        var scale = Math.Min(1, Math.Min(bounds.Width / MinWidth, bounds.Height / Height(rows.Length)));
        var (width, height) = (bounds.Width / scale, bounds.Height / scale);
        var step = height / rows.Length;
        canvas.PushClip(new RectangleGeometry(bounds));
        canvas.PushTransform(new MatrixTransform(scale, 0, 0, scale, bounds.X, bounds.Y));
        canvas.DrawRoundedRectangle(Plate, Border, new Rect(.5, .5, width - 1, height - 1), 12, 12);
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0) canvas.DrawLine(Rule, new Point(Padding - 2, step * i), new Point(width - Padding + 2, step * i));
            DrawRow(rows[i].Card, rows[i].Service, rows[i].Color, step * (i + .5) - Row / 2);
        }
        canvas.Pop();
        canvas.Pop();

        void DrawRow(SimpleCard card, Service service, Color accent, double y)
        {
            var fill = Palette.Solid(accent);
            var logoBrush = Palette.Solid(Palette.Mix(accent, Colors.White, .23));
            var right = width - Padding;
            var status = Format(card.Status, 11.5, card.Tone switch
            {
                SimpleStatus.Good => Good,
                SimpleStatus.Caution => Amber,
                SimpleStatus.Alarm => Alarm,
                _ => Muted,
            }, width: (right - Padding) * .63);
            var statusX = right - status.Width;
            Center(status, statusX, y + 18);

            const double sign = 12, nameX = Padding + sign + 5;
            canvas.PushTransform(new MatrixTransform(sign / Logos.Side, 0, 0, sign / Logos.Side, Padding + 1, y + 12));
            canvas.DrawGeometry(logoBrush, null, Logos.Of(service));
            canvas.Pop();
            var space = statusX - nameX - 7;
            var size = Math.Clamp(14 * space / (Format(card.Name, 14, Ink, bold: true).Width + 1), 10.5, 14);
            Center(Format(card.Name, size, Ink, bold: true, width: space), nameX, y + 18);

            var column = (right - Padding - ColumnGap) / 2;
            Gauge(card.Week, "Неделя", Padding);
            Gauge(card.Short, "5 часов", Padding + column + ColumnGap);

            void Gauge(SimpleGauge data, string label, double x)
            {
                var (lineY, barY) = (y + 36, y + 44);
                var info = card.Faded ? Muted : Ink;
                Center(Format(label, 11, Muted), x + 1, lineY);
                const double percentX = 46;
                var percent = Format(data.Percent, 13, info, bold: true);
                Center(percent, x + percentX, lineY);
                if (data.Reset.Length > 0)
                {
                    var resetX = Math.Max(77, percentX + percent.Width + 4);
                    var rest = column - resetX;
                    var reset = Format(data.Reset, 11, Muted);
                    if (reset.Width > rest)
                        reset = Format(data.Reset, Math.Max(9, 11 * rest / (reset.Width + 1)), Muted, width: rest);
                    Center(reset, x + resetX, lineY);
                }

                canvas.DrawRoundedRectangle(Track, null, new Rect(x, barY, column, BarHeight), 3.5, 3.5);
                if (data.Left is > 0 and { } level)
                {
                    var filled = column * level / 100;
                    var radius = Math.Min(3.5, filled / 2);
                    canvas.DrawRoundedRectangle(card.Faded ? Muted : fill, null, new Rect(x, barY, filled, BarHeight), radius, 3.5);
                }

                if (data.Even is { } even)
                {
                    var mark = Position(even, 1);
                    var top = new Point(mark, barY - 2.5);
                    var bottom = new Point(mark, barY + BarHeight + 1);
                    canvas.DrawLine(EvenShade, top, bottom);
                    canvas.DrawLine(EvenMark, top, bottom);
                }

                if (data.AtReset is { } atReset)
                {
                    const double radius = 2.9;
                    var (cx, cy) = (Position(atReset, radius + .6), barY + BarHeight / 2);
                    var diamond = new StreamGeometry();
                    using (var shape = diamond.Open())
                    {
                        shape.BeginFigure(new Point(cx, cy - radius), true, true);
                        shape.PolyLineTo([new(cx + radius, cy), new(cx, cy + radius), new(cx - radius, cy)], true, false);
                    }
                    diamond.Freeze();
                    canvas.DrawGeometry(Shade, Forecast, diamond);
                }

                double Position(double percent, double inset) => x + Math.Clamp(column * percent / 100, inset, column - inset);
            }
        }

        FormattedText Format(string text, double points, Brush brush, bool bold = false, double width = 0)
        {
            var line = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                bold ? Bold : Plain, points, brush, Math.Max(.1, pixelsPerDip * scale));
            if (width > 0) (line.MaxTextWidth, line.MaxLineCount, line.Trimming) = (width, 1, TextTrimming.CharacterEllipsis);
            return line;
        }

        void Center(FormattedText line, double x, double y) => canvas.DrawText(line, new Point(x, y - line.Height / 2));
    }

    private static Pen Line(Brush brush, double width, DashStyle? dash = null)
    {
        var pen = new Pen(brush, width);
        if (dash != null) pen.DashStyle = dash;
        pen.Freeze();
        return pen;
    }
}
