using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>The right part of the card: the shot and what an old film adds on top of it.</summary>
internal sealed partial class Art
{
    private const double View = Card.Width - Card.Table;

    /// <param name="surface">Where it is drawn: two of the glitches move ready pixels.</param>
    public void Film(Frame f, SKSurface surface, double scale)
    {
        c.Save();
        c.Scale(scale, scale);
        c.Translate(Card.Table, Card.Header);
        c.BeginPath();
        c.Rect(0, 0, View, Card.Height - Card.Header - Card.Footer);
        c.Clip();
        if (f.Pose == Pose.Bars) Bars(f.Time);
        else
        {
            var (zoom, x, y, angle) = f.Camera switch
            {
                Camera.Wide => (1, 154, 135, 0), Camera.Face => (1.65, 156, 104, 0), Camera.Mouth => (2.3, 160, 124, 0),
                Camera.Tilted => (1.35, 158, 122, -9), Camera.Mirrored => (1.25, 154, 118, 0), _ => (1.28, 160.0, 118.0, 0.0),
            };
            Push(() =>
            {
                if (f.UpsideDown) c.Translate(0, Card.Height - Card.Header - Card.Footer - FilmHeight); // His head is at the bottom: the line with the forecast must not hide it.
                zoom = 1 + (zoom - 1) * .5; // The column is narrow, so the camera comes half as close.
                var (w, h) = (View / 2 / zoom, FilmHeight / 2 / zoom);
                c.Translate(View / 2, FilmHeight / 2);
                if (f.Camera == Camera.Mirrored) c.Scale(-1, 1);
                if (angle != 0) c.Rotate(angle * Math.PI / 180);
                c.Scale(zoom, zoom);
                c.Translate(-Clamp(x, w - 30, FilmWidth - w + 30), -Clamp(y, h - 6, FilmHeight - h)); // Never beyond the edge of the set.
                SetPiece(f);
            });
            Grade(f, surface, scale);
        }
        if (f.Group is { } group) // A plate over the clothes: there is never a face.
        {
            const double size = 21, tall = 30;
            var (wide, y) = (c.Measure(group, size, 700) + 22, f.UpsideDown ? 9 : Card.Height - Card.Header - Card.Footer - tall - 7);
            Box(View / 2 - wide / 2 + 1.5, y + 2, wide, tall, 6);
            Fill("rgba(5,8,10,.55)");
            Box(View / 2 - wide / 2, y, wide, tall, 6);
            Fill("#f3e6c8");
            c.Text(group, View / 2, y + 22.5, size, "#2a1c12", .5, 700);
        }
        c.FillStyle = "#080a0c"; // The joint between the two pictures.
        c.FillRect(0, 0, 2, FilmHeight);
        c.Restore();
    }

    private void Bars(double t)
    {
        for (double i = 0; i < 7; i++)
        {
            c.FillStyle = Pick(i, "#c9c9c9", "#c8c13a", "#45bdb8", "#45b34a", "#b549ad", "#bc3a36", "#3c4bb0");
            c.FillRect(i * View / 7, 0, View / 7 + 1, 180);
        }
        c.FillStyle = "#15181b";
        c.FillRect(0, 180, View, 90);
        c.FillStyle = "rgba(8,10,12,.45)";
        c.FillRect(0, 0, View, FilmHeight);
        Box(View / 2 - 80, 92, 160, 62, 4);
        Fill("#0b0d10");
        c.Text("НЕТ ДАННЫХ", View / 2, 122, 19, "#f4efe4", .5, 700);
        c.Text("съёмка не началась", View / 2, 141, 11, "#b9b2a4", .5);
        Grain(t, .14, View);
    }

    private void Grade(Frame f, SKSurface surface, double scale)
    {
        if (f.Has(Glitch.Melt)) Shift(strip => { for (double y = 0; y < FilmHeight; y += 3) strip(y, 3, Math.Sin(y * .045 + f.Time * 6) * 6); });
        if (f.Has(Glitch.Slices)) Shift(strip =>
        {
            var n = Math.Floor(f.Time * 6);
            for (double i = 0; i < 5; i++) strip(Math.Floor(30 + H(i + n) * 200), 5 + H(i + 4) * 9, (H(i + n + 30) - .5) * 34);
        });
        Push(() =>
        {
            c.Blend = SKBlendMode.SoftLight;
            c.FillStyle = Lin(0, 0, View, FilmHeight, "rgba(255,190,110,.5)", "rgba(150,90,60,.22)", "rgba(20,50,90,.45)");
            c.FillRect(0, 0, View, FilmHeight);
        });
        c.FillStyle = Rad(View / 2, FilmHeight / 2 - 6, 205, "rgba(0,0,0,0)", "rgba(0,0,0,0)", "rgba(0,0,0,.12)", "rgba(0,0,0,.68)");
        c.FillRect(0, 0, View, FilmHeight);
        Grain(f.Time, .13, View);
        if (f.Has(Glitch.Slices)) // A stock of films that does not exist. No real marks here.
            Push(() => { c.Alpha = .42; c.Translate(View / 2, 190); c.Rotate(-.2); c.Text("ЛИМИТСТОК", 0, 0, 30, "#fff", .5, 800); });
        if (f.Pose == Pose.Gone) { c.FillStyle = "rgba(8,10,22,.42)"; c.FillRect(0, 0, View, FilmHeight); }
        if (f.Pose != Pose.Frozen) return;
        Push(() => { c.Blend = SKBlendMode.Saturation; c.FillStyle = "#777777"; c.FillRect(0, 0, View, FilmHeight); });
        c.FillStyle = "rgba(12,14,18,.28)";
        c.FillRect(0, 0, View, FilmHeight);
        foreach (var x in new[] { View / 2 - 13, View / 2 + 4 }) { Box(x, 116, 9, 34, 2); Fill("rgba(255,255,255,.85)"); }

        void Shift(Action<Action<double, double, double>> draw)
        {
            var (left, top) = (Card.Table * scale, Card.Header * scale);
            var area = SKRectI.Round(SKRect.Create((float)left, (float)top, (float)(View * scale), (float)(FilmHeight * scale)));
            using var ready = surface.Snapshot(area);
            draw((y, h, dx) => c.DrawImage(ready, SKRect.Create(0, (float)(y * scale), area.Width, (float)(h * scale)),
                SKRect.Create((float)dx, (float)y, (float)View, (float)h)));
        }
    }
}
