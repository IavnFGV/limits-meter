using System.Windows;
using System.Windows.Media;

namespace LimitsMeter.App;

/// <summary>Everything that follows from the chosen color of a card. Steel and brass stay steel and brass.</summary>
internal sealed class Palette
{
    public static readonly Color BrassHigh = Rgb(255, 224, 158);
    private static readonly Color BrassLow = Rgb(104, 68, 36);
    public static readonly Color BrassMid = Rgb(205, 150, 78);
    public static readonly Brush Brass = Down((BrassHigh, 0), (BrassMid, .4), (BrassLow, 1));
    public static readonly Brush BrassDark = Solid(BrassLow), BrassPlain = Solid(BrassMid), BrassLight = Solid(Alpha(BrassHigh, 210));
    public readonly Color Accent, Edge, High, Mid, Low, Dark, Glass, Foam, Water, Deep, CardLow;
    public readonly Brush Steel, Iron, Card, Cloud, Floor;

    public Palette(Color accent)
    {
        Accent = accent;
        Edge = Mix(accent, Rgb(38, 50, 58), .55);
        (High, Mid) = (Metal(205, 214, 216), Metal(118, 132, 139));
        (Low, Dark) = (Metal(52, 63, 71), Metal(27, 35, 42));
        Glass = Mix(accent, Rgb(6, 11, 16), .92);
        Foam = Mix(accent, Colors.White, .45);
        // Darkening a warm accent with blue makes mud, so the liquid is a richer, darker accent instead.
        (Water, Deep) = (Liquid(.63), Liquid(.27));
        CardLow = Mix(accent, Rgb(7, 11, 16), .95);
        Steel = Down((High, 0), (Mid, .28), (Low, 1));
        Iron = Down((Mid, 0), (Low, .35), (Dark, 1));
        Card = Down((Mix(accent, Rgb(20, 28, 36), .90), 0), (CardLow, 1));
        Cloud = Down((Mix(accent, Colors.White, .10), 0), (Mix(accent, Rgb(10, 30, 42), .30), .45), (Mix(accent, Rgb(10, 30, 42), .60), 1));
        Floor = Down((Alpha(Edge, 70), 0), (Alpha(Edge, 0), 1));

        Color Metal(byte r, byte g, byte b) => Mix(Rgb(r, g, b), accent, .16);
        Color Liquid(double light)
        {
            var mean = (accent.R + accent.G + accent.B) / 3.0;
            return Rgb(One(accent.R), One(accent.G), One(accent.B));
            byte One(byte part) => (byte)Math.Clamp((mean + (part - mean) * 1.45) * light + .5, 0, 255);
        }
    }

    public static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
    public static Color Alpha(Color color, double alpha) => Color.FromArgb((byte)Math.Clamp(alpha, 0, 255), color.R, color.G, color.B);
    public static Color Mix(Color a, Color b, double part)
    {
        return Rgb(One(a.R, b.R), One(a.G, b.G), One(a.B, b.B));
        byte One(byte from, byte to) => (byte)(from * (1 - part) + to * part + .5);
    }

    public static Brush Solid(Color color) => Frozen(new SolidColorBrush(color));
    public static Brush Solid(byte r, byte g, byte b, double alpha = 255) => Solid(Alpha(Rgb(r, g, b), alpha));

    /// <summary>From top to bottom: the light always falls from above.</summary>
    public static Brush Down(params (Color Color, double At)[] stops) =>
        Frozen(new LinearGradientBrush(Stops(stops), new Point(0, 0), new Point(0, 1)));

    public static Brush Glow(params (Color Color, double At)[] stops) => Frozen(new RadialGradientBrush(Stops(stops)));

    private static GradientStopCollection Stops((Color Color, double At)[] stops) =>
        new(stops.Select(stop => new GradientStop(stop.Color, stop.At)));

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
