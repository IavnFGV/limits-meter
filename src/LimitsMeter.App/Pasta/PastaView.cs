using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LimitsMeter.Core;
using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>One card of the pasta scene. It is drawn into a bitmap, and only the part that has changed.</summary>
internal sealed class PastaView : DrawingVisual, IDisposable
{
    /// <summary>At the size of 100%. The wide one shows two groups of limits.</summary>
    public const double Width = 360, Height = 225, Wide = Width * Card.Wide / Card.Width, Tall = Height * Card.Tall / Card.Height;

    /// <summary>One group of limits.</summary>
    public readonly record struct Part(Portion Data, CardText Text);

    private readonly Service service;
    private readonly WriteableBitmap picture;
    private readonly Canvas canvas = new();
    private readonly Art art;
    private readonly Juggler juggler = new();
    private readonly double scale;
    private Part own, other;
    private bool ready;
    private (string Name, string Color, CostumeInfo Costume, string Eater, string First, string Second) look;
    private object? drawnTable, drawnFilm;
    private double waited;

    /// <summary>Two bowls and an eater with masks between them.</summary>
    public bool Double { get; }

    public PastaView(Service service, bool both, double zoom, Sprites sprites)
    {
        (this.service, Double) = (service, both);
        var (width, height) = both ? (Wide, Tall) : (Width, Height);
        picture = new WriteableBitmap((int)Math.Round(width * zoom), (int)Math.Round(height * zoom), 96, 96, PixelFormats.Pbgra32, null);
        scale = picture.PixelWidth / (both ? Card.Wide : Card.Width);
        art = new Art(canvas, sprites);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        using var visual = RenderOpen();
        visual.DrawImage(picture, new Rect(0, 0, width, height));
    }

    /// <summary>Seconds between two pictures; null when nothing moves.</summary>
    public double? Period => !ready ? 1 : Double ? juggler.Period(own.Data, other.Data) : juggler.Own.Period(own.Data);

    /// <param name="second">The other group of limits, only for the wide card.</param>
    /// <param name="masks">What he puts on for the second bowl.</param>
    public void Write(Part first, Part? second, string name, string color, CostumeInfo costume, string eater, (string First, string Second) masks)
    {
        (own, other, ready, look) = (first, second ?? first, true, (name, color, costume, eater, masks.First, masks.Second));
    }

    /// <summary>The numbers as they are, without motion.</summary>
    public void Settle()
    {
        if (Double) juggler.Settle(own.Data, other.Data);
        else juggler.Own.Settle(own.Data);
        Draw();
    }

    public void Step(double seconds)
    {
        waited += seconds;
        if (Period is { } period && waited < period - .012) return; // The timer is not exact.
        if (Double) juggler.Step(Math.Min(waited, 1), own.Data, other.Data);
        else juggler.Own.Step(Math.Min(waited, 1), own.Data);
        waited = 0;
        Draw();
    }

    public void Draw()
    {
        if (!ready) return;
        var one = juggler.Own.Frame(own.Data, look.Costume, look.Eater, service == Service.Antigravity);
        var (shot, left, right) = Double ? juggler.Frames(own.Data, other.Data, look.Costume, look.Eater, look.First, look.Second) : (one, one, one);
        var (card, beside) = (Card.For(service, look.Name, look.Color, own.Data, juggler.Own, own.Text), Double ? Card.For(service, look.Name, look.Color, other.Data, juggler.Other, other.Text) : null);
        // While he does not eat, the tables change only together with their numbers.
        var still = Busy(left) || Busy(right) || shot.Pose is Pose.Cheers or Pose.Unmasks ? null : (object)(Still(card), beside == null ? null : Still(beside), look);
        var table = still == null || !still.Equals(drawnTable);
        var calm = shot with { Glitches = [], Pasta = 0, Sauce = 0 };
        if (!table && Period == null && calm.Equals(drawnFilm)) return;
        (drawnTable, drawnFilm) = (still, calm);

        picture.Lock();
        try
        {
            using (var surface = SKSurface.Create(new SKImageInfo(picture.PixelWidth, picture.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul), picture.BackBuffer, picture.BackBufferStride))
            {
                canvas.Target = surface.Canvas;
                if (table && beside != null) art.Wide(card, beside, left, right, scale);
                else if (table) art.Table(card, shot, scale);
                art.Film(shot, surface, scale);
                art.Border(card.Color, picture.PixelWidth, picture.PixelHeight, scale); // Last: the film is drawn up to the edge.
                surface.Canvas.Flush();
                canvas.Finish();
            }
            var (edge, end, head) = ((int)(Card.Table * scale), Double ? Math.Min(picture.PixelWidth, (int)Math.Ceiling(Card.Width * scale)) : picture.PixelWidth, (int)(Card.Header * scale));
            if (table) picture.AddDirtyRect(new Int32Rect(0, 0, picture.PixelWidth, picture.PixelHeight));
            else picture.AddDirtyRect(new Int32Rect(edge, head, end - edge, picture.PixelHeight - head));
        }
        finally { picture.Unlock(); }

        static bool Busy(Frame frame) => frame.Pose is Pose.Eats or Pose.Cheers or Pose.Unmasks;
        static object Still(Card card) => (card with { Data = card.Data with { WeekLeft = null, ShortLeft = null } }, Rules.Wait(card.Data.WeekLeft), Rules.Wait(card.Data.ShortLeft));
    }

    public void Dispose() => canvas.Dispose();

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
