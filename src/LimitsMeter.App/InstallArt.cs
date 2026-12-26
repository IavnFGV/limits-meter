using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LimitsMeter.Core;

namespace LimitsMeter.App;

/// <summary>
/// The steam engine while an update is being installed: the vessels are filled as far as the installation has come and somebody turns the wheel by hand.
/// Everything is in its place: the fire is lit and the engine runs until the widget opens.
/// The pictures are drawn beforehand, because then the program is closed. Units are those of the card.
/// </summary>
internal sealed class InstallArt
{
    public const int Levels = 51, Turns = 40;
    private const double StripTop = CardArt.Height + 3, StripHeight = 25;
    public static readonly Size Whole = new(CardArt.Width, StripTop + StripHeight);
    public static readonly Rect WaterArea = new(16, 14, 117, 139), LabelArea = new(16, 14, 117, 58), EngineArea = new(20, 84, 268, 100);
    private static readonly Typeface Bold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
        Heavy = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal);
    private static readonly Brush Cream = Palette.Solid(255, 248, 232), Plain = Palette.Solid(255, 244, 219), Shade = Palette.Solid(6, 14, 20, 110);
    private readonly Pen outline = new(Palette.Solid(6, 14, 20, 225), 3.4) { LineJoin = PenLineJoin.Round };
    private readonly CardArt art;
    private readonly CardArt.Sprite[] tank, boiler;
    private readonly double scale;
    private readonly string build;

    /// <param name="build">Short, it stands on the plate of the boiler.</param>
    public InstallArt(double scale, string build)
    {
        (this.scale, this.build) = (scale, build);
        art = new CardArt(Settings.ColorOf(new Settings().CodexColor)!.Value, scale);
        (tank, boiler) = (Pair(CardArt.TankGlass, .9), Pair(CardArt.BoilerGlass, .7));

        CardArt.Sprite[] Pair(Rect vessel, double height)
        {
            var (behind, before) = art.Waves(vessel, 100, height);
            return [behind, before];
        }
    }

    /// <summary>What does not move: the card with two holes for the water and the line under it.</summary>
    public void Card(DrawingContext canvas)
    {
        canvas.DrawImage(art.Card, new Rect(0, 0, CardArt.Width, CardArt.Height));
        var accent = Palette.Solid(art.Accent);
        canvas.DrawRoundedRectangle(null, new Pen(accent, 1.6), art.Name, 9, 9);
        Text(canvas, "Limits Meter", 14, Center(art.Name), Palette.Solid(Palette.Mix(art.Accent, Colors.White, .8)), Heavy);
        Text(canvas, "обновление", 12, new(224, 54), Plain, Bold);
        Text(canvas, build, 10, new(CardArt.Inlet + 50, 91), Plain, Bold);
        var strip = new Rect(.7, StripTop + .7, CardArt.Width - 1.4, StripHeight - 1.4);
        canvas.DrawRoundedRectangle(Palette.Solid(Palette.Mix(art.Accent, Palette.Rgb(7, 11, 16), .85)), new Pen(accent, 1.4), strip, 8, 8);
        Text(canvas, "Ставим обновление. Виджет откроется сам", 9.5, Center(strip), Cream, Bold);
    }

    /// <param name="share">How much is installed, from 0 to 1.</param>
    public void Water(DrawingContext canvas, double share)
    {
        Fill(CardArt.TankGlass, tank, share);
        Fill(CardArt.BoilerGlass, boiler, share);

        void Fill(Rect vessel, CardArt.Sprite[] waves, double level)
        {
            canvas.PushClip(new RectangleGeometry(vessel));
            canvas.DrawRectangle(art.Glass, null, vessel);
            for (var i = 0; i < waves.Length && level > 0; i++)
            {
                // The crests run while the level goes up: a whole number of waves, so that nothing jumps at the end.
                var run = (i == 0 ? 1 - level * 2 % 1 : level * 3 % 1) % 1;
                canvas.PushTransform(new TranslateTransform(-run * CardArt.WaveLength(vessel), vessel.Height * (1 - level)));
                canvas.DrawImage(waves[i].Image, waves[i].Area);
                canvas.Pop();
            }
            canvas.DrawRectangle(Shade, null, vessel);
            canvas.Pop();
        }
    }

    /// <param name="turn">Part of one turn of the wheel, from 0 to 1. The end is the beginning.</param>
    /// <param name="lit">With fire and steam.</param>
    public void Engine(DrawingContext canvas, double turn, bool lit)
    {
        var angle = turn * 2 * Math.PI;
        var (_, y, slide, head) = Machine.Linkage(angle);
        if (lit) Fire(canvas, angle);
        Put(canvas, art.Wheel, new RotateTransform(turn * 360).Value, Machine.WheelX, Machine.WheelY);
        Put(canvas, art.Rim, Matrix.Identity, Machine.WheelX, Machine.WheelY);
        Put(canvas, art.Piston, Matrix.Identity, head, Machine.WheelY);
        var lean = Math.Asin((y - Machine.WheelY) / Machine.Rod);
        Put(canvas, art.Rod, new RotateTransform(lean * 180 / Math.PI).Value, slide, Machine.WheelY);
        if (lit) Steam(canvas, angle);
    }

    private void Fire(DrawingContext canvas, double angle)
    {
        const double heat = .8, floor = CardArt.Ground - 2;
        Put(canvas, art.Heat, new Matrix(.9, 0, 0, .9, 0, 0), 73, 163, .65);
        for (var i = -2; i <= 2; i++)
        {
            var flick = Math.Sin((2 + (i & 1)) * angle + i * 2.4);
            var tall = (1 - Math.Abs(i) * .17) * (5 + 11 * heat + flick * 2.4);
            var lean = Math.Sin(angle + i) * 1.9;
            foreach (var (tongue, width, part) in new[] { (art.Flame, 4.3, 1.0), (art.Core, 2.3, .58) })
                Put(canvas, tongue, new Matrix(width / 5, 0, -lean * part / 18, tall * part / 18, 0, 0), 73 + i * (5 + 3.4 * heat), floor);
        }
        Put(canvas, art.Grate, Matrix.Identity, 0, 0);
        Put(canvas, art.Ember, Matrix.Identity, 0, 0, .8);
    }

    private void Steam(DrawingContext canvas, double angle)
    {
        var (right, left) = Machine.Strokes(angle);
        for (var i = 0; i < 6; i++)
        {
            var age = Math.Clamp(((i < 3 ? right : left) - .46 - i % 3 * .035) / .46, 0, 1);
            var seen = .95 * (1 - age) * Math.Clamp(age * 9, 0, 1);
            if (i < 3) Put(canvas, art.Puff[0], new Matrix((3 + 5.8 * age) / 10.5, 0, 0, (2.7 + 5 * age) / 9.3, 0, 0), 176 + 19 * age, 107 - 11 * age * age, seen);
            else Put(canvas, art.Puff[0], new Matrix((2.7 + 4 * age) / 10.5, 0, 0, (2.4 + 3.6 * age) / 9.3, 0, 0), 128 - 11 * age, 149 - 3 * age * age, seen);
        }
    }

    private static void Put(DrawingContext canvas, CardArt.Sprite sprite, Matrix shape, double x, double y, double seen = 1)
    {
        shape.Translate(x, y);
        canvas.PushTransform(new MatrixTransform(shape));
        canvas.PushOpacity(seen);
        canvas.DrawImage(sprite.Image, sprite.Area);
        canvas.Pop();
        canvas.Pop();
    }

    /// <summary>The number on the glass of the tank.</summary>
    public void Label(DrawingContext canvas, int percent)
    {
        Text(canvas, $"{percent}\u00A0%", 21, new(74, 37), Cream, Bold, outlined: true);
        Text(canvas, "ГОТОВО", 10, new(74, 60), Plain, Bold, outlined: true);
    }

    private static Point Center(Rect box) => new(box.X + box.Width / 2, box.Y + box.Height / 2);

    private void Text(DrawingContext canvas, string words, double points, Point center, Brush brush, Typeface face, bool outlined = false)
    {
        var text = new FormattedText(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, points * 96 / 72, brush, scale);
        var place = new Point(center.X - text.Width / 2, center.Y - text.Height / 2 - 1);
        if (outlined) canvas.DrawGeometry(null, outline, text.BuildGeometry(place));
        canvas.DrawText(text, place);
    }

    /// <summary>Pictures of one place of the card, one under another.</summary>
    public BitmapSource Sheet(Rect area, int count, Action<DrawingContext, int> draw)
    {
        var (width, height) = Pixels(area.Size, scale);
        var sheet = new RenderTargetBitmap(width, height * count, 96, 96, PixelFormats.Pbgra32);
        for (var i = 0; i < count; i++)
        {
            var one = new DrawingVisual();
            using (var canvas = one.RenderOpen())
            {
                canvas.PushClip(new RectangleGeometry(new Rect(0, height * i, width, height)));
                canvas.PushTransform(new MatrixTransform(scale, 0, 0, scale, -area.X * scale, height * i - area.Y * scale));
                draw(canvas, i);
            }
            sheet.Render(one);
        }
        sheet.Freeze();
        return sheet;
    }

    public static (int Width, int Height) Pixels(Size size, double scale) => ((int)Math.Round(size.Width * scale), (int)Math.Round(size.Height * scale));

    /// <summary>One moment as the window shows it.</summary>
    public void Moment(DrawingContext canvas, double share, double turn, bool lit)
    {
        Water(canvas, share);
        Card(canvas);
        Engine(canvas, turn, lit);
        Label(canvas, (int)Math.Round(share * 100));
    }
}
