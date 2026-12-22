using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LimitsMeter.Core;

namespace LimitsMeter.App;

/// <summary>
/// Pictures of one card, drawn once for a color and a scale. Motion only turns, shifts and fades them.
/// Units are those of the card, 290 x 188. The one with two engines is wider: its right half is the left one in a mirror, with a common wheel.
/// </summary>
internal sealed class CardArt
{
    public const double Width = 290, Wide = 2 * Machine.WheelX, Height = 188, Ground = 172;
    /// <summary>The pipe through which the boiler is filled.</summary>
    public const int Inlet = 31;
    private const double Gland = Machine.WheelY;
    private static readonly Brush Pin = Palette.Solid(46, 28, 14);
    private static readonly Pen Outline = Line(Palette.Solid(0, 0, 0, 130), 1), BrassEdge = Line(Palette.Solid(20, 14, 8, 170), .7);
    public static readonly Rect TankGlass = new(16.4, 14.4, 115.2, 58.2), BoilerGlass = new(28.4, 109.4, 89.2, 43.2);
    public readonly Rect Name;
    public readonly bool Twin;
    public readonly double Full;
    private double Plate => Twin ? 80 : 124; // Of the weekly clock.
    private readonly Palette colors;
    private readonly double scale;

    /// <summary>The card with two holes where the water shows through.</summary>
    public readonly ImageSource Card;
    /// <summary>Spokes, counterweight and crank. Rim: what looks the same at every angle and keeps its light.</summary>
    public readonly Sprite Wheel, Rim;
    /// <summary>Piston, its rod and the crosshead; the origin is the piston.</summary>
    public readonly Sprite Piston;
    /// <summary>The origin is the crosshead pin, the other end is the crank pin.</summary>
    public readonly Sprite Rod;
    public readonly Sprite Bubble, Alarm, Heat, Flame, Core, Grate, Ember, Drop, Even;
    /// <summary>For each engine: with two of them the steam has a slight tint, cold or warm, so that it is seen whose it is.</summary>
    public readonly Sprite[] Puff, Steam;
    public readonly Brush Glass, Foam;
    public readonly Color Accent;

    /// <param name="Area">Where the picture lies around its origin.</param>
    public sealed record Sprite(ImageSource Image, Rect Area);

    public CardArt(Color accent, double scale, bool twin = false)
    {
        (colors, Accent) = (new Palette(accent), accent);
        (this.scale, Twin, Full) = (scale, twin, twin ? Wide : Width);
        Name = twin ? new((Wide - 170) / 2, 6, 170, 31) : new(145, 6, 137, 31);
        (Glass, Foam) = (Palette.Solid(colors.Glass), Palette.Solid(colors.Foam));
        var all = new Rect(0, 0, Full, Height);
        var tank = Punch(Image(all, Back), Holes(TankGlass, 29.1));
        var whole = Punch(Image(all, canvas =>
        {
            canvas.DrawImage(tank, Whole(tank));
            Front(canvas);
        }), Holes(BoilerGlass, 21.6));
        Card = Frozen(Image(all, canvas =>
        {
            canvas.DrawImage(whole, Whole(whole));
            Halves(canvas, _ => canvas.DrawGeometry(null, Round(Palette.Solid(255, 255, 255, 52), 2.4), Shape("33,123 | CurveTo 50,112.5,35,116,42,112.5 | LineTo 72,112.5")));
        }));
        Wheel = Make(new Rect(-36, -36, 72, 72), Spokes);
        Rim = Make(new Rect(-40, -40, 80, 80), Ring);
        Piston = Make(new Rect(-4, -10, 48, 20), PistonAndRod);
        Rod = Make(new Rect(-5, -6, 66, 12), ConnectingRod);
        Color[] tints = twin ? [Palette.Rgb(184, 218, 255), Palette.Rgb(255, 214, 172)] : [Palette.Rgb(236, 243, 245)];
        Puff = [.. tints.Select(tint => Glowing(10.5, 9.3, (tint, 0), (Palette.Alpha(tint, 153), .5), (Palette.Alpha(tint, 0), 1)))];
        Alarm = Glowing(46, 36, (Color.FromArgb(255, 235, 30, 42), 0), (Color.FromArgb(0, 235, 30, 42), 1));
        Heat = Glowing(52, 21, (Color.FromArgb(255, 255, 128, 40), 0), (Color.FromArgb(0, 255, 90, 20), 1));
        Bubble = Make(new Rect(-2.5, -2.5, 5, 5), canvas => canvas.DrawEllipse(Palette.Solid(Palette.Alpha(colors.Foam, 89)),
            Line(Foam, .7), new Point(), 1.9, 1.9));
        Flame = Tongue(Palette.Solid(244, 104, 32, 235));
        Core = Tongue(Palette.Solid(255, 220, 120, 245));
        Grate = Make(new Rect(49, Ground - 4, 48, 6), canvas =>
            Box(canvas, colors.Iron, Line(Palette.Solid(0, 0, 0, 140), .7), 50, Ground - 3, 46, 4, 1.5));
        Ember = Make(new Rect(53, Ground - 4, 40, 4), canvas => canvas.DrawLine(Round(Palette.Solid(255, 140, 50), 1),
            new Point(54, Ground - 2.4), new Point(92, Ground - 2.4)));
        Steam = [.. tints.Select(tint => Make(new Rect(0, -8, 30, 16), canvas => canvas.DrawRectangle(Palette.Solid(twin ? tint : Palette.Rgb(226, 238, 240)), null, new Rect(0, -8, 30, 16))))];
        // Where the water would stand if the quota were used evenly: a line across the glass, so that it is read as a level.
        Even = Make(new Rect(-62, -2, 124, 4), canvas =>
        {
            for (var x = -60; x < 60; x += 8)
            {
                canvas.DrawLine(Round(Palette.Solid(10, 12, 14, 230), 3.8), new Point(x, 0), new Point(x + 4.6, 0));
                canvas.DrawLine(Round(Palette.Solid(255, 214, 92), 2), new Point(x, 0), new Point(x + 4.6, 0));
            }
        });
        Drop = Make(new Rect(-2, -2, 4, 4), canvas => canvas.DrawEllipse(Foam, null, new Point(), 1.1, 1.1));
    }

    /// <summary>
    /// Two wave crests, each one wave longer than the vessel on both sides: shifted sideways they run without end.
    /// </summary>
    public (Sprite Behind, Sprite Before) Waves(Rect vessel, double value, double height)
    {
        var level = vessel.Top + vessel.Height * (1 - value / 100);
        var length = WaveLength(vessel);
        var area = new Rect(vessel.Left - length, vessel.Top - 4, vessel.Width + 2 * length, vessel.Height + 6);
        return (Make(area, canvas => canvas.DrawGeometry(Palette.Solid(Palette.Alpha(colors.Foam, 200)), null, Crest(1))),
            Make(area, canvas => canvas.DrawGeometry(Palette.Down((colors.Water, 0), (colors.Deep, 1)), null, Crest(0))));

        Geometry Crest(double up)
        {
            var points = new List<Point> { new(area.Left, vessel.Bottom + 1) };
            for (var x = area.Left; x <= area.Right + 1; x += 2)
                points.Add(new Point(x, level - up + height * Math.Sin((x - vessel.Left) * 2 * Math.PI / length)));
            points.Add(new Point(area.Right + 1, vessel.Bottom + 1));
            return Polygon(points);
        }
    }

    public static double WaveLength(Rect vessel) => 2 * Math.PI * vessel.Width / (8 * .95);

    // ---------------------------------------------------------------- the still parts
    private void Back(DrawingContext canvas)
    {
        Box(canvas, colors.Card, Line(Palette.Solid(colors.Accent), 3), 1.5, 1.5, Full - 3, 185, 11);
        Halves(canvas, _ => canvas.DrawEllipse(Palette.Glow((Palette.Alpha(colors.Accent, 46), 0), (Palette.Alpha(colors.Accent, 0), 1)), null, new Point(92, 82), 90, 78));
        canvas.DrawRectangle(colors.Floor, null, new Rect(3, Ground, Full - 6, 13));
        Halves(canvas, _ => Tank(canvas));
    }

    private void Tank(DrawingContext canvas)
    {
        Shadow(canvas, 76, 62, 6);
        // The tank hangs on a beam, so its bottom is in sight.
        Box(canvas, colors.Steel, Line(Palette.Solid(0, 0, 0, 130), .7), 30, 2, 86, 3.5, 1.5);
        foreach (var x in new[] { 47, 99 })
        {
            Box(canvas, colors.Iron, Line(Palette.Solid(0, 0, 0, 120), .7), x - 2, 4, 4, 6, 1);
            Box(canvas, colors.Steel, Line(Palette.Solid(0, 0, 0, 120), .7), x - 6, 7.5, 12, 3.5, 1.5);
        }
        Box(canvas, Palette.Solid(0, 0, 0, 90), null, 12.5, 12, 126, 69, 34.5);
        Box(canvas, colors.Steel, Outline, 11, 9, 126, 69, 34.5);
        Box(canvas, Palette.Solid(colors.Dark), null, 15, 13, 118, 61, 30.5);
        for (var x = 51; x <= 95; x += 11)
            foreach (var y in new[] { 11, 76 }) canvas.DrawEllipse(Palette.Solid(Palette.Alpha(colors.Dark, 210)), null, new Point(x, y), 1, 1);
    }

    /// <summary>With two engines everything is drawn once more in a mirror.</summary>
    private void Halves(DrawingContext canvas, Action<bool> draw)
    {
        draw(false);
        if (!Twin) return;
        canvas.PushTransform(new MatrixTransform(-1, 0, 0, 1, Wide, 0));
        draw(true);
        canvas.Pop();
    }

    private Geometry Holes(Rect glass, double radius)
    {
        var holes = new GeometryGroup { Children = { new RectangleGeometry(glass, radius, radius) } };
        if (Twin) holes.Children.Add(new RectangleGeometry(new Rect(Wide - glass.Right, glass.Top, glass.Width, glass.Height), radius, radius));
        return holes;
    }

    private void Front(DrawingContext canvas)
    {
        Shadow(canvas, Machine.WheelX, 42, 6);
        Halves(canvas, mirrored => Engine(canvas, mirrored));
        Box(canvas, Palette.Solid(0, 0, 0, 90), null, Name.X + 1, Name.Y + 2, Name.Width, Name.Height, 9);
        Box(canvas, Palette.Solid(Palette.Mix(colors.Accent, Palette.Rgb(7, 9, 11), .8)), null, Name.X, Name.Y, Name.Width, Name.Height, 9);
        // The wheel stand and the place of the wheel.
        Leg(canvas, 239, 244, 126, 215, 230);
        Leg(canvas, 246, 251, 126, 260, 275);
        canvas.DrawEllipse(Palette.Solid(Palette.Alpha(colors.CardLow, 120)), null, new Point(Machine.WheelX, Machine.WheelY), 33, 33);
    }

    private void Engine(DrawingContext canvas, bool mirrored)
    {
        canvas.DrawGeometry(null, Round(Palette.Solid(255, 255, 255, 50), 2.6), Shape("22,36 | CurveTo 47,18,25,26,35,18 | LineTo 84,18"));
        // Weekly supply: a short pipe leads from its clock into the tank. The sign with the name stands on the clock.
        Pipe(canvas, "158,54 | LineTo 136,54", 6);
        Flange(canvas, 138, 54, 4, 11);
        foreach (var x in Twin ? new[] { 200 } : [186, 260]) Box(canvas, colors.Iron, Line(Palette.Solid(0, 0, 0, 120), .7), x, Name.Bottom, 5, 6, 1);
        // Supply of the 5-hour boiler: down from the tank through the clock.
        Clock(canvas, 158, 54, Plate);
        Leg(canvas, 32, 45, 148, 24, 39);
        Leg(canvas, 101, 114, 148, 107, 122);
        Shadow(canvas, 160, 36, 5);
        Pipe(canvas, "118,128 | LineTo 136,128", 6);
        Box(canvas, Palette.Solid(0, 0, 0, 90), null, 24.5, 107, 100, 54, 27);
        Box(canvas, colors.Steel, Outline, 23, 104, 100, 54, 27);
        Box(canvas, Palette.Solid(colors.Dark), null, 27, 108, 92, 46, 23);
        // Drawn over the boiler, so that the pipe is seen to go right into it.
        Pipe(canvas, $"{Inlet},76 | LineTo {Inlet},113", 6);
        Flange(canvas, Inlet, 106, 12, 4);
        Clock(canvas, Inlet, 91, 92);
        // Base, crosshead guides, cylinder and its two exhaust pipes, one for each half.
        if (!mirrored) Box(canvas, colors.Steel, Line(Palette.Solid(0, 0, 0, 120), .7), 134, Ground - 5, Twin ? Wide - 268 : 150, 5, 1.5);
        Leg(canvas, 141, 149, 134, 136, 147);
        Leg(canvas, 157, 165, 134, 159, 170);
        Leg(canvas, 194, 198, 130, 192, 200);
        Pipe(canvas, "165.5,118 | LineTo 165.5,110 | CurveTo 168.5,107,165.5,108,166.5,107 | LineTo 172,107", 3.8);
        Flange(canvas, 173, 107, 2.5, 7);
        Pipe(canvas, "138.5,138 | LineTo 138.5,146 | CurveTo 135.5,149,138.5,148,137.5,149 | LineTo 132,149", 3.8);
        Flange(canvas, 131, 149, 2.5, 7);
        Box(canvas, colors.Steel, Outline, 134, Gland - 13, 36, 26, 4);
        Box(canvas, Glass, null, 137, Gland - 8.5, 30, 17, 2);
        foreach (var x in new[] { 136.5, 167.5 })
            foreach (var y in new[] { -10.7, 10.7 })
                canvas.DrawEllipse(Palette.Solid(Palette.Alpha(colors.Dark, 220)), null, new Point(x, Gland + y), .9, .9);
        Flange(canvas, 132.5, Gland, 4, 11);
        Flange(canvas, 165.5, Gland - 13, 7, 2.6);
        Flange(canvas, 138.5, Gland + 13, 7, 2.6);
        Flange(canvas, 171.5, Gland, 4, 11);
        foreach (var y in new[] { -7.8, 5.3 }) Box(canvas, colors.Steel, Line(Palette.Solid(0, 0, 0, 150), .6), 172, Gland + y, 29, 2.5, .8); // They end before the wheel.
    }

    private void Clock(DrawingContext canvas, double x, double y, double width)
    {
        // The same steel frame, dark lip and glass as on the boiler.
        Box(canvas, colors.Steel, Outline, x, y - 12, width, 24, 12);
        Box(canvas, Palette.Solid(colors.Dark), null, x + 3, y - 9, width - 6, 18, 9);
        Box(canvas, Glass, null, x + 4, y - 8, width - 8, 16, 8);
        canvas.DrawEllipse(Palette.Brass, BrassEdge, new Point(x, y), 10, 10);
        canvas.DrawEllipse(Palette.Solid(250, 243, 224), null, new Point(x, y), 7.4, 7.4);
        canvas.DrawLine(Round(Palette.Solid(45, 36, 28), 1.4), new Point(x, y), new Point(x, y - 5));
        canvas.DrawLine(Round(Palette.Solid(176, 62, 40), 1.4), new Point(x, y), new Point(x + 3.6, y + 1.8));
    }

    private void Leg(DrawingContext canvas, double left, double right, double top, double footLeft, double footRight) =>
        canvas.DrawGeometry(colors.Iron, Line(Palette.Solid(0, 0, 0, 90), .8),
            Polygon([new(left, top), new(right, top), new(footRight, Ground), new(footLeft, Ground)]));

    private static void Pipe(DrawingContext canvas, string path, double width)
    {
        var line = Shape(path);
        canvas.DrawGeometry(null, Round(Palette.Solid(10, 12, 14, 170), width + 2), line);
        canvas.DrawGeometry(null, Round(Palette.BrassDark, width), line);
        canvas.DrawGeometry(null, Round(Palette.BrassPlain, width * .66), line);
        canvas.DrawGeometry(null, Round(Palette.BrassLight, width * .22), Moved(line, -.6, -.8));
    }

    private static void Flange(DrawingContext canvas, double x, double y, double width, double height) =>
        Box(canvas, Palette.Brass, BrassEdge, x - width / 2, y - height / 2, width, height, 1.4);

    private static void Shadow(DrawingContext canvas, double x, double radius, double height) => canvas.DrawEllipse(
        Palette.Glow((Color.FromArgb(150, 0, 0, 0), 0), (Color.FromArgb(0, 0, 0, 0), 1)), null, new Point(x, Ground), radius, height);

    // ---------------------------------------------------------------- the moving parts
    private void Spokes(DrawingContext canvas)
    {
        for (var i = 0; i < 3; i++)
        {
            var end = new Point(32 * Math.Cos(i * Math.PI / 3), 32 * Math.Sin(i * Math.PI / 3));
            var start = new Point(-end.X, -end.Y);
            canvas.DrawLine(Round(Palette.Solid(colors.Dark), 3.4), start, end);
            canvas.DrawLine(Round(Palette.Solid(colors.Mid), 2), start, end);
        }
        var weight = new List<Point>();
        for (var i = 0; i <= 12; i++)
        {
            var outer = i <= 6;
            var angle = Math.PI + (outer ? i - 3 : 9.5 - i) * .17;
            var radius = outer ? 31.5 : 22;
            weight.Add(new Point(radius * Math.Cos(angle), radius * Math.Sin(angle)));
        }
        // Shines along the rim: light from above would turn together with the wheel.
        var shine = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new Point(), GradientOrigin = new Point(), RadiusX = 32, RadiusY = 32 };
        shine.GradientStops.Add(new GradientStop(Palette.BrassMid, .72));
        shine.GradientStops.Add(new GradientStop(Palette.BrassHigh, 1));
        shine.Freeze();
        canvas.DrawGeometry(shine, Line(Palette.Solid(20, 14, 8, 170), .8), Polygon(weight));
        canvas.DrawLine(Round(Palette.Solid(colors.Dark), 8), new Point(), new Point(Machine.Crank, 0));
        canvas.DrawLine(Round(Palette.Solid(colors.Mid), 5.6), new Point(), new Point(Machine.Crank, 0));
    }

    private void Ring(DrawingContext canvas)
    {
        canvas.DrawEllipse(null, Line(Palette.Solid(8, 11, 14, 200), 7.4), new Point(), 34.8, 34.8);
        canvas.DrawEllipse(null, Line(colors.Steel, 5.8), new Point(), 34.8, 34.8);
        canvas.DrawEllipse(null, Line(Palette.Solid(Palette.Alpha(Palette.BrassMid, 220)), 1), new Point(), 32, 32);
        canvas.DrawEllipse(Palette.Brass, Line(Palette.Solid(20, 14, 8, 190), .8), new Point(), 6.5, 6.5);
        canvas.DrawEllipse(Palette.Solid(colors.Dark), null, new Point(), 2.2, 2.2);
    }

    private void PistonAndRod(DrawingContext canvas)
    {
        canvas.DrawLine(Round(Palette.Solid(colors.Dark), 4.4), new Point(), new Point(Machine.PistonRod, 0));
        canvas.DrawLine(Round(Palette.Solid(colors.High), 2.6), new Point(0, -.4), new Point(Machine.PistonRod, -.4));
        Box(canvas, colors.Steel, Line(Palette.Solid(0, 0, 0, 170), .7), -2.5, -8, 5, 16, 1);
        Box(canvas, colors.Steel, Line(Palette.Solid(0, 0, 0, 170), .8), Machine.PistonRod - 4, -5.1, 8, 10.2, 1.5);
    }

    private static void ConnectingRod(DrawingContext canvas)
    {
        var (start, end) = (new Point(), new Point(Machine.Rod, 0));
        canvas.DrawLine(Round(Pin, 6), start, end);
        canvas.DrawLine(Round(Palette.BrassPlain, 4.2), start, end);
        canvas.DrawLine(Round(Palette.BrassLight, 1.2), new Point(0, -.8), new Point(Machine.Rod, -.8));
        canvas.DrawEllipse(Palette.Brass, Line(Pin, .7), start, 3, 3);
        canvas.DrawEllipse(Palette.Brass, Line(Pin, .7), end, 3.6, 3.6);
        canvas.DrawEllipse(Pin, null, end, 1.3, 1.3);
    }

    /// <summary>A tongue of fire 5 wide to each side and 18 high, standing on the origin.</summary>
    private Sprite Tongue(Brush brush) => Make(new Rect(-6, -19, 12, 20), canvas => canvas.DrawGeometry(brush, null,
        Shape("-5,0 | CurveTo 0,-18,-5.75,-9,-0.5,-10.8 | CurveTo 5,0,1.25,-9.9,5.75,-8.1 | ClosePath 1")));

    private Sprite Glowing(double width, double height, params (Color, double)[] stops) =>
        Make(new Rect(-width, -height, 2 * width, 2 * height), canvas => canvas.DrawEllipse(Palette.Glow(stops), null, new Point(), width, height));

    // ---------------------------------------------------------------- tools
    private Sprite Make(Rect area, Action<DrawingContext> draw)
    {
        var image = Frozen(Image(area, draw));
        return new Sprite(image, new Rect(area.Left, area.Top, image.PixelWidth / scale, image.PixelHeight / scale));
    }

    private Rect Whole(BitmapSource picture) => new(0, 0, picture.PixelWidth / scale, picture.PixelHeight / scale);

    private BitmapSource Image(Rect area, Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (var canvas = visual.RenderOpen())
        {
            canvas.PushTransform(new MatrixTransform(scale, 0, 0, scale, -area.Left * scale, -area.Top * scale));
            draw(canvas);
        }
        var target = new RenderTargetBitmap((int)Math.Ceiling(area.Width * scale - 1e-6), (int)Math.Ceiling(area.Height * scale - 1e-6), 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return target;
    }

    /// <summary>A plain copy of the pixels: the drawing surface itself is not needed any more.</summary>
    private static BitmapSource Frozen(BitmapSource picture)
    {
        var stride = picture.PixelWidth * 4;
        var pixels = new byte[stride * picture.PixelHeight];
        picture.CopyPixels(pixels, stride, 0);
        var copy = BitmapSource.Create(picture.PixelWidth, picture.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        copy.Freeze();
        return copy;
    }

    /// <summary>Makes the inside of the shape transparent, with a smooth edge.</summary>
    private BitmapSource Punch(BitmapSource picture, Geometry hole)
    {
        var mask = Image(new Rect(0, 0, Full, Height), canvas => canvas.DrawGeometry(Brushes.White, null, hole));
        var stride = picture.PixelWidth * 4;
        byte[] pixels = new byte[stride * picture.PixelHeight], holes = new byte[pixels.Length];
        picture.CopyPixels(pixels, stride, 0);
        mask.CopyPixels(holes, stride, 0);
        for (var i = 0; i < pixels.Length; i++) pixels[i] = (byte)(pixels[i] * (255 - holes[i | 3]) / 255);
        var result = BitmapSource.Create(picture.PixelWidth, picture.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }

    private static void Box(DrawingContext canvas, Brush brush, Pen? pen, double x, double y, double width, double height, double radius) =>
        canvas.DrawRoundedRectangle(brush, pen, new Rect(x, y, width, height), radius, radius);

    private static Pen Line(Brush brush, double width)
    {
        var pen = new Pen(brush, width);
        pen.Freeze();
        return pen;
    }

    private static Pen Round(Brush brush, double width)
    {
        var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    private static Geometry Moved(Geometry shape, double x, double y)
    {
        var copy = shape.Clone();
        copy.Transform = new MatrixTransform(shape.Transform.Value * new Matrix(1, 0, 0, 1, x, y));
        copy.Freeze();
        return copy;
    }

    private static Geometry Polygon(IReadOnlyList<Point> points)
    {
        var shape = new StreamGeometry();
        using (var draw = shape.Open())
        {
            draw.BeginFigure(points[0], true, true);
            draw.PolyLineTo([.. points.Skip(1)], true, true);
        }
        shape.Freeze();
        return shape;
    }

    /// <summary>"x,y | LineTo x,y | CurveTo x,y,control,control | ClosePath 1": the end comes first, then the control points.</summary>
    private static Geometry Shape(string text)
    {
        var parts = text.Split(" | ");
        var shape = new StreamGeometry();
        using (var draw = shape.Open())
        {
            var closed = parts[^1].StartsWith("ClosePath");
            draw.BeginFigure(Points(parts[0])[0], closed, closed);
            foreach (var part in parts.Skip(1).Where(part => !part.StartsWith("ClosePath")))
            {
                var points = Points(part[(part.IndexOf(' ') + 1)..]);
                if (points.Length == 1) draw.LineTo(points[0], true, true);
                else draw.BezierTo(points[1], points[2], points[0], true, true);
            }
        }
        shape.Freeze();
        return shape;

        static Point[] Points(string list)
        {
            var numbers = list.Split(',').Select(number => double.Parse(number, CultureInfo.InvariantCulture)).ToArray();
            return [.. Enumerable.Range(0, numbers.Length / 2).Select(i => new Point(numbers[2 * i], numbers[2 * i + 1]))];
        }
    }
}
