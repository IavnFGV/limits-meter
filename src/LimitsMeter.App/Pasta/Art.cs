using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>A point; written as [x, y] in lists.</summary>
[System.Runtime.CompilerServices.CollectionBuilder(typeof(Dot), nameof(From))]
internal readonly record struct Dot(double X, double Y) : IEnumerable<double>
{
    public static Dot From(ReadOnlySpan<double> pair) => new(pair[0], pair[1]);
    public IEnumerator<double> GetEnumerator() { yield return X; yield return Y; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Pictures that do not change, drawn once for this size. Shared by all cards.</summary>
internal sealed class Sprites(double scale) : IDisposable
{
    private readonly Dictionary<string, SKImage> ready = [];

    public double Scale { get; } = scale;

    public SKImage Get(string key, double x, double y, double w, double h, Canvas c, Action draw)
    {
        if (ready.TryGetValue(key, out var known)) return known;
        using var surface = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(w * Scale), (int)Math.Ceiling(h * Scale), SKColorType.Bgra8888, SKAlphaType.Premul));
        var old = c.Target;
        c.Target = surface.Canvas;
        c.Save();
        (c.Alpha, c.Blur, c.Blend) = (1, 0, SKBlendMode.SrcOver);
        c.Scale(Scale, Scale);
        c.Translate(-x, -y);
        draw();
        c.Restore();
        c.Target = old;
        return ready[key] = surface.Snapshot();
    }

    public void Dispose()
    {
        foreach (var image in ready.Values) image.Dispose();
        ready.Clear();
    }
}

/// <summary>
/// The drawing of the scene. Knows nothing about limits or the order of shots: gets a ready Frame.
/// Units: the whole card is 480 x 320, the film is 312 x 270 and only its left 188 are seen.
/// </summary>
internal sealed partial class Art(Canvas c, Sprites sprites)
{
    private const double Tau = Math.PI * 2, FilmWidth = 312, FilmHeight = 270;

    private void Sprite(string key, double x, double y, double w, double h, Action draw, double? at = null)
    {
        var image = sprites.Get(key, x, y, w, h, c, draw);
        c.DrawImage(image, new SKRect(0, 0, (float)(w * sprites.Scale), (float)(h * sprites.Scale)), SKRect.Create((float)x, (float)(at ?? y), (float)w, (float)h));
    }

    /// <summary>Chance that is always the same: 0 to 1 for a number.</summary>
    private static double H(double n)
    {
        var x = Math.Sin(n * 91.7 + 13.3) * 43758.5453;
        return x - Math.Floor(x);
    }

    private static double Clamp(double value, double from = 0, double to = 1) => Math.Max(from, Math.Min(to, value));
    private static double Lerp(double from, double to, double part) => from + (to - from) * part;
    private static double Ease(double part) => (part = Clamp(part)) * part * (3 - 2 * part);
    private static double Span(double part, double from, double to) => Ease((part - from) / (to - from));
    private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y) is > 0 and var length ? length : 1;
    private static T Pick<T>(double i, params T[] from) => from[(int)i];

    private static void Pair(Action<double> draw) { draw(-1); draw(1); }

    private void Push(Action draw)
    {
        c.Save();
        draw();
        c.Restore();
    }

    private void At(double x, double y, double angle, Action draw)
    {
        c.Save();
        c.Translate(x, y);
        if (angle != 0) c.Rotate(angle);
        draw();
        c.Restore();
    }

    private void Fill(Ink ink) { c.FillStyle = ink; c.Fill(); }
    private void Stroke(Ink ink, double width) => c.Stroke(ink, width);
    private Ink Lin(double x0, double y0, double x1, double y1, params string[] stops) => c.Linear(x0, y0, x1, y1, stops);
    private Ink Rad(double x, double y, double r, params string[] stops) => c.Radial(x, y, r, stops);
    private static Ink Rgba(int r, int g, int b, double a) => new(new SKColor((byte)r, (byte)g, (byte)b, (byte)Math.Round(a * 255)));

    private void Oval(double x, double y, double rx, double ry, double angle = 0)
    {
        c.BeginPath();
        c.Ellipse(x, y, Math.Max(.01, rx), Math.Max(.01, ry), angle, 0, Tau);
    }

    private void Oval(double x, double y, double r) => Oval(x, y, r, r);
    private void Box(double x, double y, double w, double h, double r = 0) { c.BeginPath(); c.RoundRect(x, y, w, h, r); }

    private void Poly(Dot[] points)
    {
        c.BeginPath();
        foreach (var point in points) c.LineTo(point.X, point.Y);
        c.ClosePath();
    }

    private void Line(Dot[] points, string ink, double width)
    {
        (c.LineCap, c.LineJoin) = (SKStrokeCap.Round, SKStrokeJoin.Round);
        c.BeginPath();
        foreach (var point in points) c.LineTo(point.X, point.Y);
        Stroke(ink, width);
    }

    private static readonly SKImage Noise = MakeNoise();

    private static SKImage MakeNoise()
    {
        using var map = new SKBitmap(new SKImageInfo(256, 256, SKColorType.Gray8, SKAlphaType.Opaque));
        var bytes = new byte[256 * 256];
        for (var i = 0; i < bytes.Length; i++) bytes[i] = (byte)(H(i * 4 * .37) * 255);
        System.Runtime.InteropServices.Marshal.Copy(bytes, 0, map.GetPixels(), bytes.Length);
        return SKImage.FromBitmap(map);
    }

    private void Grain(double time, double strength, double width) => Push(() =>
    {
        (c.Blend, c.Alpha) = (SKBlendMode.Overlay, strength);
        var n = Math.Floor(time * 12);
        var place = SKMatrix.CreateScale(.5f, .5f).PostConcat(SKMatrix.CreateTranslation((float)(H(n) * 90), (float)(H(n + 5) * 90)));
        c.FillStyle = c.Gradient(Noise.ToShader(SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, new SKSamplingOptions(SKFilterMode.Linear), place));
        c.FillRect(0, 0, width, FilmHeight);
    });

    /// <summary>Only the mask, for the choice of the eater.</summary>
    public void Portrait(string eater) => Mask(eater, new Mood(0, 0, new(0, .3), .12, .4));
}
