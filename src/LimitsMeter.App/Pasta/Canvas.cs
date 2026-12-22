using System.Collections.Concurrent;
using System.Globalization;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>A color or a gradient to fill or draw a line with. A color is written as in CSS: #rgb, #rrggbb or rgba(r,g,b,a).</summary>
internal readonly struct Ink
{
    private static readonly ConcurrentDictionary<string, SKColor> Known = new();
    public readonly SKColor Color;
    public readonly SKShader? Shader;

    public Ink(SKColor color) => Color = color;
    public Ink(SKShader shader) => (Color, Shader) = (SKColors.Black, shader);

    public static implicit operator Ink(string text) => new(Parse(text));

    public static SKColor Parse(string text) => Known.GetOrAdd(text, static value =>
    {
        if (value[0] == '#') return SKColor.Parse(value);
        var parts = value[(value.IndexOf('(') + 1)..^1].Split(',').Select(part => double.Parse(part, CultureInfo.InvariantCulture)).ToArray();
        return new SKColor((byte)parts[0], (byte)parts[1], (byte)parts[2], (byte)Math.Round(parts[3] * 255));
    });
}

/// <summary>
/// The scene was first drawn for a canvas of a browser. This gives the same words on top of Skia,
/// so a drawing can be moved between the two without changing a number.
/// </summary>
internal sealed class Canvas : IDisposable
{
    private record struct State(Ink Fill, Ink Stroke, double Width, SKStrokeCap Cap, SKStrokeJoin Join, double Alpha, double Blur, SKBlendMode Blend, double[]? Dash);

    private static readonly ConcurrentDictionary<int, SKTypeface> Faces = new();
    private readonly Stack<State> saved = new();
    private readonly List<IDisposable> used = []; // Gradients live until the picture is ready.
    private readonly SKPaint paint = new() { IsAntialias = true };
    private readonly SKPathBuilder builder = new();
    private SKPath? ready; // What has been built so far; made only when it is needed.
    private bool empty = true;
    private readonly SKFont font = new() { Edging = SKFontEdging.Antialias, Subpixel = true };
    private State now = new("#000", "#000", 1, SKStrokeCap.Butt, SKStrokeJoin.Miter, 1, 0, SKBlendMode.SrcOver, null);

    public SKCanvas Target { get; set; } = null!;
    public Ink FillStyle { set => now.Fill = value; }
    public SKStrokeCap LineCap { set => now.Cap = value; }
    public SKStrokeJoin LineJoin { set => now.Join = value; }
    public double Alpha { get => now.Alpha; set => now.Alpha = value; }
    /// <summary>In units of the drawing; 0 is sharp.</summary>
    public double Blur { set => now.Blur = value; }
    public SKBlendMode Blend { set => now.Blend = value; }
    public double[] Dash { set => now.Dash = value; }

    public void Save() { Target.Save(); saved.Push(now); }
    public void Restore() { Target.Restore(); now = saved.Pop(); }
    public void Translate(double x, double y) => Target.Translate((float)x, (float)y);
    public void Rotate(double angle) => Target.RotateRadians((float)angle);
    public void Scale(double x, double y) => Target.Scale((float)x, (float)y);
    public void Clip() => Target.ClipPath(Path, SKClipOperation.Intersect, antialias: true);

    public void BeginPath()
    {
        Change().Reset();
        empty = true;
    }

    public void ClosePath() => Change().Close();
    public void MoveTo(double x, double y) => Change().MoveTo((float)x, (float)y);
    public void LineTo(double x, double y)
    {
        if (empty) MoveTo(x, y);
        else Change().LineTo((float)x, (float)y);
    }
    public void QuadraticCurveTo(double cx, double cy, double x, double y) => Change().QuadTo((float)cx, (float)cy, (float)x, (float)y);
    public void BezierCurveTo(double ax, double ay, double bx, double by, double x, double y) =>
        Change().CubicTo((float)ax, (float)ay, (float)bx, (float)by, (float)x, (float)y);
    public void Rect(double x, double y, double w, double h) => Change().AddRect(Box(x, y, w, h));
    public void RoundRect(double x, double y, double w, double h, double r) => Change().AddRoundRect(Box(x, y, w, h), (float)r, (float)r);
    public void Arc(double x, double y, double r, double from, double to, bool back = false) => Ellipse(x, y, r, r, 0, from, to, back);

    public void Ellipse(double x, double y, double rx, double ry, double turn, double from, double to, bool back = false)
    {
        const double full = 2 * Math.PI, degrees = 180 / Math.PI;
        var sweep = to - from;
        if (back && sweep is > 0 and < full) sweep -= full;
        else if (!back && sweep is < 0 and > -full) sweep += full;
        var whole = Math.Abs(sweep) >= full - 1e-9;
        if (whole && turn == 0)
        {
            Change().AddOval(Box(x - rx, y - ry, 2 * rx, 2 * ry));
            return;
        }
        using var arc = new SKPathBuilder();
        var oval = Box(-rx, -ry, 2 * rx, 2 * ry);
        if (whole) arc.AddOval(oval);
        else arc.AddArc(oval, (float)(from * degrees), (float)(sweep * degrees));
        using var shape = arc.Detach();
        var place = SKMatrix.CreateRotation((float)turn).PostConcat(SKMatrix.CreateTranslation((float)x, (float)y));
        var mode = empty || whole ? SKPathAddMode.Append : SKPathAddMode.Extend; // An arc goes on from where the line has stopped.
        Change().AddPath(shape, in place, mode);
    }

    public void Fill()
    {
        Prepare(now.Fill);
        Target.DrawPath(Path, paint);
        Clean();
    }

    public void Stroke(Ink ink, double width)
    {
        Prepare(ink);
        (paint.Style, paint.StrokeWidth, paint.StrokeCap, paint.StrokeJoin, paint.StrokeMiter) = (SKPaintStyle.Stroke, (float)width, now.Cap, now.Join, 10);
        if (now.Dash is { } dash) paint.PathEffect = SKPathEffect.CreateDash(dash.Select(part => (float)part).ToArray(), 0);
        Target.DrawPath(Path, paint);
        paint.PathEffect?.Dispose();
        paint.PathEffect = null;
        paint.Style = SKPaintStyle.Fill;
        Clean();
    }

    public void FillRect(double x, double y, double w, double h)
    {
        Prepare(now.Fill);
        Target.DrawRect(Box(x, y, w, h), paint);
        Clean();
    }

    public void DrawPath(SKPath shape)
    {
        Prepare(now.Fill);
        Target.DrawPath(shape, paint);
        Clean();
    }

    public void DrawImage(SKImage image, SKRect from, SKRect to)
    {
        Prepare("#000");
        Target.DrawImage(image, from, to, new SKSamplingOptions(SKFilterMode.Linear), paint);
        Clean();
    }

    public Ink Linear(double x0, double y0, double x1, double y1, params string[] stops) => Gradient(SKShader.CreateLinearGradient(
        new((float)x0, (float)y0), new((float)x1, (float)y1), stops.Select(Ink.Parse).ToArray(), SKShaderTileMode.Clamp));

    public Ink Radial(double x, double y, double r, params string[] stops) => Gradient(SKShader.CreateRadialGradient(
        new((float)x, (float)y), (float)r, stops.Select(Ink.Parse).ToArray(), SKShaderTileMode.Clamp));

    public Ink Gradient(SKShader shader)
    {
        used.Add(shader);
        return new(shader);
    }

    public double Measure(string text, double size, int weight) => Font(size, weight).MeasureText(text);

    /// <param name="align">0 left, .5 centre, 1 right.</param>
    public void Text(string text, double x, double y, double size, Ink ink, double align = 0, int weight = 600)
    {
        var face = Font(size, weight);
        Prepare(ink);
        Target.DrawText(text, (float)(x - (align > 0 ? face.MeasureText(text) * align : 0)), (float)y, SKTextAlign.Left, face, paint);
        Clean();
    }

    /// <summary>The picture is ready: what was made for it can go.</summary>
    public void Finish()
    {
        foreach (var item in used) item.Dispose();
        used.Clear();
    }

    public void Dispose()
    {
        Finish();
        paint.Dispose();
        ready?.Dispose();
        builder.Dispose();
        font.Dispose();
    }

    private SKPath Path => ready ??= builder.Snapshot();

    private SKPathBuilder Change()
    {
        ready?.Dispose();
        (ready, empty) = (null, false);
        return builder;
    }

    private static SKRect Box(double x, double y, double w, double h) => SKRect.Create((float)x, (float)y, (float)w, (float)h);

    private SKFont Font(double size, int weight)
    {
        font.Typeface = Faces.GetOrAdd(weight, static value =>
            SKTypeface.FromFamilyName("Segoe UI", value, (int)SKFontStyleWidth.Normal, SKFontStyleSlant.Upright));
        font.Size = (float)size;
        return font;
    }

    private void Prepare(Ink ink)
    {
        paint.Color = ink.Color.WithAlpha((byte)Math.Round(ink.Color.Alpha * Math.Clamp(now.Alpha, 0, 1)));
        paint.Shader = ink.Shader;
        paint.BlendMode = now.Blend;
        if (now.Blur > 0) paint.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)now.Blur);
    }

    private void Clean()
    {
        paint.Shader = null;
        if (paint.MaskFilter == null) return;
        paint.MaskFilter.Dispose();
        paint.MaskFilter = null;
    }
}
