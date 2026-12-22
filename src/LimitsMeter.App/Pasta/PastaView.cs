using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using LimitsMeter.Core;
using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>One card of the pasta scene. It is drawn into a bitmap, and only the part that has changed.</summary>
internal sealed class PastaView : DrawingVisual, IDisposable
{
    /// <summary>At the size of 100%.</summary>
    public const double Width = 360, Height = 225;

    private readonly record struct Scenery(Portion Data, CardText Text, string Name, string Color, CostumeInfo Costume, string Eater, bool UpsideDown, string? Group);
    private readonly Service service;
    private readonly WriteableBitmap picture;
    private readonly Canvas canvas = new();
    private readonly Art art;
    private readonly Director director = new();
    private readonly double scale;
    private Portion data = new(null, null, null, null, null, null, .2);
    private CardText? text;
    private (string Name, string Color, CostumeInfo Costume, string Eater, string? Group) look = ("", "#fff", Script.Costumes[^1], "shaggy", null);
    private Scenery? next; // Waits for the middle of the turn.
    private bool disposed;
    private object? drawnTable, drawnFilm;
    private double waited;

    public PastaView(Service service, double zoom, Sprites sprites)
    {
        this.service = service;
        picture = new WriteableBitmap((int)Math.Round(Width * zoom), (int)Math.Round(Height * zoom), 96, 96, PixelFormats.Pbgra32, null);
        scale = picture.PixelWidth / Card.Width;
        art = new Art(canvas, sprites);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        using var visual = RenderOpen();
        visual.DrawImage(picture, new Rect(0, 0, Width, Height));
    }

    /// <summary>Seconds between two pictures; null when nothing moves.</summary>
    public double? Period => director.Period(data);

    /// <summary>His head is down. The two groups of Antigravity differ by this.</summary>
    public bool UpsideDown { get; private set; }

    /// <param name="moves">The card may turn over before the eyes; else it is changed at once.</param>
    public void Write(Portion portion, CardText words, string name, string color, CostumeInfo costume, string eater, bool upsideDown, string? group, bool moves)
    {
        var wanted = new Scenery(portion, words, name, color, costume, eater, upsideDown, group);
        if (next != null) { next = wanted; return; }
        if (text == null || upsideDown == UpsideDown) { Take(wanted); return; }
        if (!moves) { Take(wanted); director.Settle(data); return; }
        // The card becomes flat, and its other side opens.
        next = wanted;
        var turn = new ScaleTransform(1, 1, 0, Height / 2);
        Transform = turn;
        var close = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(.32)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        close.Completed += (_, _) =>
        {
            if (disposed || next is not { } other) return;
            next = null;
            Take(other);
            director.Settle(data); // Other limits, not a refill.
            Draw();
            turn.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(.55)) { EasingFunction = new BackEase { Amplitude = .25, EasingMode = EasingMode.EaseOut } });
        };
        turn.BeginAnimation(ScaleTransform.ScaleYProperty, close);
    }

    private void Take(Scenery other)
    {
        (data, text, look, UpsideDown) = (other.Data, other.Text, (other.Name, other.Color, other.Costume, other.Eater, other.Group), other.UpsideDown);
    }

    /// <summary>The numbers as they are, without motion.</summary>
    public void Settle()
    {
        director.Settle(data);
        Draw();
    }

    public void Step(double seconds)
    {
        waited += seconds;
        if (Period is { } period && waited < period - .012) return; // The timer is not exact.
        director.Step(Math.Min(waited, 1), data);
        waited = 0;
        Draw();
    }

    public void Draw()
    {
        if (text == null) return;
        var frame = director.Frame(data, look.Costume, look.Eater, UpsideDown) with { Group = look.Group };
        var card = Card.For(service, look.Name, look.Color, data, director, text);
        // While he does not eat, the left part changes only together with its numbers.
        var still = frame.Pose is Pose.Eats or Pose.Cheers or Pose.Unmasks ? null : (object)(card with { Data = card.Data with { WeekLeft = null, ShortLeft = null } },
            Rules.Wait(data.WeekLeft), Rules.Wait(data.ShortLeft), look, UpsideDown);
        var table = still == null || !still.Equals(drawnTable);
        var film = frame with { Glitches = [], Pasta = 0, Sauce = 0 } is var key && (Period != null || !key.Equals(drawnFilm));
        if (!table && !film) return;
        (drawnTable, drawnFilm) = (still, frame with { Glitches = [], Pasta = 0, Sauce = 0 });

        picture.Lock();
        try
        {
            using (var surface = SKSurface.Create(new SKImageInfo(picture.PixelWidth, picture.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul), picture.BackBuffer, picture.BackBufferStride))
            {
                canvas.Target = surface.Canvas;
                if (table) art.Table(card, frame, scale);
                if (film) art.Film(frame, surface, scale);
                art.Border(card.Color, picture.PixelWidth, picture.PixelHeight, scale); // Last: the film is drawn up to the edge.
                surface.Canvas.Flush();
                canvas.Finish();
            }
            var (edge, head) = ((int)(Card.Table * scale), (int)(Card.Header * scale));
            if (table) picture.AddDirtyRect(new Int32Rect(0, 0, picture.PixelWidth, picture.PixelHeight));
            else picture.AddDirtyRect(new Int32Rect(edge, head, picture.PixelWidth - edge, picture.PixelHeight - head));
        }
        finally { picture.Unlock(); }
    }

    public void Dispose()
    {
        disposed = true;
        canvas.Dispose();
    }

    /// <summary>The mask alone, for the choice of the eater.</summary>
    public static BitmapSource Portrait(string eater, int side)
    {
        const double seen = 172;
        var bitmap = new WriteableBitmap(side, side, 96, 96, PixelFormats.Pbgra32, null);
        using var canvas = new Canvas();
        using var sprites = new Sprites(side / seen * 1.5);
        bitmap.Lock();
        using (var surface = SKSurface.Create(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Premul), bitmap.BackBuffer, bitmap.BackBufferStride))
        {
            canvas.Target = surface.Canvas;
            canvas.Scale(side / seen, side / seen);
            canvas.Translate(seen / 2, seen / 2 + 8);
            new Art(canvas, sprites).Portrait(eater);
            surface.Canvas.Flush();
            canvas.Finish();
        }
        bitmap.AddDirtyRect(new Int32Rect(0, 0, side, side));
        bitmap.Unlock();
        bitmap.Freeze();
        return bitmap;
    }
}
