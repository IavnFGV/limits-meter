using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>The kitchen and what the holidays add to it.</summary>
internal sealed partial class Art
{
    private void Room(Costume wear)
    {
        Sprite("room-" + wear, -40, -20, FilmWidth + 80, FilmHeight + 40, () =>
        {
            bool night = wear == Costume.Halloween, space = wear == Costume.Space;
            c.FillStyle = night ? Lin(0, 0, 0, 230, "#1c1030", "#3a1c4a", "#1a0d1f") : space ? Lin(0, 0, 0, 230, "#4a545d", "#69757f", "#2f373e") : wear == Costume.Chef ? Lin(0, 0, 0, 230, "#3f5b58", "#6d8a7e", "#33453f") : Lin(0, 0, 0, 230, "#2c3b3f", "#4d5c56", "#2a2f2b");
            c.FillRect(-40, -20, 400, 320);
            Push(() =>
            {
                c.Blur = 1.6;
                if (space)
                {
                    for (double i = 0; i < 7; i++) { Box(-38 + i * 58, -18, 54, 240, 6); Fill(Lin(0, 0, 0, 220, "#8b98a2", "#5c6973", "#39434b")); }
                }
                else if (!night)
                {
                    for (double j = 0; j < 9; j++) for (double i = 0; i < 12; i++)
                    {
                        Box(-38 + i * 34 + (j % 2) * 17, 10 + j * 19, 32, 17, 2); Fill(Rgba(255, 244, 220, .05 + H(i * 3 + j) * .07));
                    }
                }
                var win = (double x, double y, double w, double h, Ink sky) =>
                {
                    Box(x - 5, y - 5, w + 10, h + 10, 3); Fill(night ? "#160c1c" : "#c9b79a"); c.FillStyle = sky;
                    c.FillRect(x, y, w, h);
                };
                if (space)
                {
                    Oval(50, 80, 50, 50); Fill("#2b333a");
                    Push(() =>
                    {
                        Oval(50, 80, 42, 42); c.Clip(); c.FillStyle = "#04060f"; c.FillRect(0, 0, 120, 140);
                        for (double i = 0; i < 40; i++) { Oval(10 + H(i) * 90, 38 + H(i + 5) * 90, .5 + H(i + 9)); Fill("#fff"); }
                        Oval(34, 130, 62, 62); Fill(Rad(20, 90, 80, "#a9e2ff", "#3c8bd0", "#0e3a78")); Oval(30, 88, 18, 6, .3);
                        Fill("rgba(255,255,255,.75)"); Oval(58, 100, 14, 8, .5); Fill("rgba(110,170,90,.8)");
                    });
                    for (double i = 0; i < 4; i++) { Box(246, 40 + i * 24, 46, 16, 3); Fill(Pick(i, "#2f8f6a", "#c98d2f", "#2f6f9f", "#a33d33")); }
                }
                else if (night)
                {
                    win(14, 30, 74, 92, Lin(0, 30, 0, 120, "#23264f", "#5a3a6a")); Oval(56, 62, 18);
                    Fill(Rad(52, 58, 22, "#fffbe0", "#f4e4a0", "#d9b95c")); c.FillStyle = "#160c1c"; c.FillRect(49, 30, 4, 92);
                    c.FillRect(14, 74, 74, 4);
                }
                else
                {
                    win(12, 34, 70, 88, wear == Costume.Santa ? Lin(0, 30, 0, 120, "#0e1c3a", "#2f4a7a") : Lin(0, 30, 0, 120, "#27324f", "#a8674a", "#e09a58"));
                    c.FillStyle = "#c9b79a"; c.FillRect(45, 34, 4, 88); c.FillRect(12, 74, 70, 4);
                    c.FillStyle = "#5d3f26"; c.FillRect(226, 84, 90, 6); c.FillRect(226, 132, 90, 6);
                    foreach (var (q, x, y, w) in new (string, double, double, double)[] { ("#b2452c", 232, 58, 14), ("#d9b04a", 250, 62, 12), ("#5f7f58", 268, 54, 13), ("#e6dccb", 286, 64, 15), ("#d9b04a", 234, 108, 15), ("#7c4a30", 256, 104, 12), ("#c5ccc9", 274, 110, 18) })
                    {
                        Box(x, y, w, (y < 90 ? 84 : 132) - y, 3); Fill(q);
                    }
                }
            });
            // The lamp is the main light of the scene.
            if (!night && !space) Push(() =>
            {
                c.Blur = 1.1; c.FillStyle = "#1b1712"; c.FillRect(215, -20, 1.6, 40); c.BeginPath(); c.MoveTo(198, 34);
                c.QuadraticCurveTo(202, 18, 216, 18); c.QuadraticCurveTo(230, 18, 234, 34); c.ClosePath();
                Fill("#8f2e1c"); Oval(216, 34, 14, 4); Fill("#fff2c4");
            });
            Push(() =>
            {
                c.Blend = SKBlendMode.Screen;
                c.FillStyle = night ? Rad(56, 62, 150, "rgba(180,160,90,.4)", "rgba(90,60,120,.14)", "rgba(0,0,0,0)") : space ? Rad(150, 0, 220, "rgba(190,220,255,.35)", "rgba(0,0,0,0)") : Rad(216, 40, 190, "rgba(255,205,120,.62)", "rgba(255,160,80,.16)", "rgba(0,0,0,0)");
                c.FillRect(-40, -20, 400, 320);
            });
            if (wear == Costume.Santa)
            {
                Push(() =>
                {
                    c.Blur = 1.2;
                    for (double j = 0; j < 4; j++)
                    {
                        double w = 26 + j * 13; double y = 88 + j * 30; Poly([[288 - w, y + 34], [288, y - 18], [288 + w, y + 34]]);
                        Fill(Lin(260, y, 320, y + 30, "#3d8a55", "#1c5233", "#0d2c1b"));
                    }
                });
                for (double i = 0; i < 18; i++)
                {
                    double y = 96 + H(i) * 118; double x = 288 + (H(i + 4) - .5) * (y - 66) * .85; Oval(x, y, 3.4);
                    Fill(Rad(x - 1, y - 1, 4.6, "#fff", Pick(i % 3, "#ff5c4a", "#ffd35c", "#6cc5ff"), "#5a1a10"));
                }
            }
            if (wear == Costume.Halloween)
            {
                foreach (var (x, y, s) in new (double, double, double)[] { (118, 32, 1), (232, 44, 1.3), (264, 92, .8), (96, 70, .7) }) At(x, y, (H(x) - .5) * .5, () =>
                {
                    c.Scale(s, s); c.BeginPath(); c.MoveTo(0, 3); c.QuadraticCurveTo(-5, -5, -15, -4); c.QuadraticCurveTo(-11, 0, -12, 5);
                    c.QuadraticCurveTo(-7, 1, -4, 6); c.LineTo(0, 9); c.LineTo(4, 6); c.QuadraticCurveTo(7, 1, 12, 5);
                    c.QuadraticCurveTo(11, 0, 15, -4); c.QuadraticCurveTo(5, -5, 0, 3); Fill("#0b0610");
                });
                c.LineCap = SKStrokeCap.Round;
                for (double i = 0; i < 6; i++)
                {
                    double a = Math.PI / 2 + i * Math.PI / 10; c.BeginPath(); c.MoveTo(312, 14);
                    c.LineTo(312 + Math.Cos(a) * 74, 14 + Math.Sin(a) * 74); Stroke("rgba(230,225,240,.32)", .7);
                }
                for (double r = 16; r < 74; r += 13)
                {
                    c.BeginPath();
                    for (double i = 0; i < 6; i++)
                    {
                        double a = Math.PI / 2 + i * Math.PI / 10;
                        c.LineTo(312 + Math.Cos(a) * r * (i % 2 != 0 ? .95 : 1), 14 + Math.Sin(a) * r);
                    }
                    Stroke("rgba(230,225,240,.32)", .7);
                }
            }
            if (wear == Costume.Birthday)
            {
                c.BeginPath(); c.MoveTo(-10, 24); c.QuadraticCurveTo(150, 60, 322, 22); Stroke("#efe6d0", 1);
                for (double i = 0; i < 15; i++)
                {
                    double k = (i + .5) / 15; double x = Lerp(-10, 322, k); double y = 24 + 34 * 4 * k * (1 - k) * .52;
                    Poly([[x - 8, y], [x + 8, y + .5], [x, y + 17]]); Fill(Pick(i % 4, "#f2688f", "#ffd95c", "#5fc7e4", "#8fd97a"));
                }
                foreach (var (x, y, q) in new (double, double, string)[] { (34, 118, "#e64a5e"), (62, 98, "#ffcc4a"), (276, 112, "#4fb4e0") })
                {
                    c.BeginPath(); c.MoveTo(x, y + 26); c.QuadraticCurveTo(x + 8, y + 60, x - 2, 214); Stroke("rgba(255,255,255,.5)", .7);
                    Oval(x, y, 19, 24); Fill(Rad(x - 7, y - 9, 34, "#ffffff", q, "#3b1a20"));
                    Poly([[x - 3, y + 27], [x, y + 23], [x + 3, y + 27]]); Fill(q);
                }
            }
        });
    }

    private void Garland(double t)
    {
        c.BeginPath(); c.MoveTo(-10, 18); c.QuadraticCurveTo(80, 50, 160, 20); c.QuadraticCurveTo(240, 50, 322, 18);
        Stroke("#17301f", 1.6);
        for (double i = 0; i < 16; i++)
        {
            double k = (i % 8 + .5) / 8; double x = (i < 8 ? -10 : 160) + k * 166; double y = 19 + 64 * k * (1 - k);
            var on = (i + Math.Floor(t * 1.5)) % 3 != 0; var q = Pick(i % 4, "#ff5a45", "#ffd45a", "#5fd58a", "#63b8ff");
            if (on) Push(() =>
            {
                c.Blend = SKBlendMode.Screen; Oval(x, y + 3, 11); Fill(Rad(x, y + 3, 11, q, "rgba(0,0,0,0)"));
            });
            Oval(x, y + 3, 2.4, 3.4); Fill(on ? q : "#3a3a34");
        }
    }

    private void SnowOn(double t)
    {
        Push(() =>
        {
            c.BeginPath(); c.Rect(12, 34, 70, 88); c.Clip();
            for (double i = 0; i < 34; i++)
            {
                double y = 34 + (H(i) * 88 + t * (9 + H(i + 3) * 9)) % 88;
                Oval(12 + (H(i + 8) * 70 + Math.Sin(t + i) * 3 + 70) % 70, y, .8 + H(i + 2) * .8); Fill("rgba(255,255,255,.85)");
            }
            c.FillStyle = "rgba(201,183,154,.9)"; c.FillRect(45, 34, 4, 88); c.FillRect(12, 74, 70, 4);
        });
    }

    private void Decor(Costume wear, double w, double h)
    {
        if (wear is not (Costume.Halloween or Costume.Birthday or Costume.Santa)) return;
        Push(() =>
        {
            c.Translate(w, h); c.Scale(.62, .62);
            Sprite("decor-" + wear, -40, -45, 80, 80, () =>
            {
                if (wear == Costume.Halloween) At(0, 0, 0, () =>
                {
                    foreach (var (x, r) in new (double, double)[] { (-15, 14), (15, 14), (-7, 16), (7, 16), (0, 15) })
                    {
                        Oval(x, 0, r, 19); Fill(Lin(x - r, -10, x + r, 12, "#ffab3d", "#dc6a12", "#7d2f06"));
                    }
                    Box(-3, -26, 6, 10, 2); Fill("#4f7a33");
                    Push(() =>
                    {
                        foreach (var glow in new double[] { 4, 0 }) // The light first, then the cuts themselves.
                        {
                            c.Blur = glow;
                            var ink = glow > 0 ? "#ffcf4a" : "#ffe27a";
                            Poly([[-15, -4], [-9, -11], [-4, -4]]); Fill(ink);
                            Poly([[4, -4], [9, -11], [15, -4]]); Fill(ink);
                            Poly([[-16, 3], [-9, 6], [-6, 3], [0, 7], [6, 3], [9, 6], [16, 3], [9, 13], [-9, 13]]); Fill(ink);
                        }
                    });
                });
                if (wear == Costume.Birthday) At(0, 12, 0, () =>
                {
                    Box(-24, -18, 48, 22, 4); Fill(Lin(-24, 0, 24, 0, "#fff3e2", "#e2b7a0")); c.BeginPath();
                    c.MoveTo(-24, -14);
                    for (double i = 0; i < 6; i++) c.QuadraticCurveTo(-20 + i * 8, -2 - (i % 2) * 5, -16 + i * 8, -14);
                    c.LineTo(24, -19); c.LineTo(-24, -19); c.ClosePath(); Fill("#e26a8a");
                    foreach (var x in new double[] { -13, 0, 13 })
                    {
                        Box(x - 1.3, -32, 2.6, 14, 1); Fill("#7ac7e8"); Oval(x, -36, 2, 4); Fill(Rad(x, -35, 4, "#fffbd0", "#ff9a2e"));
                    }
                });
                if (wear == Costume.Santa) At(4, 12, 0, () =>
                {
                    Box(-22, -26, 34, 28, 2); Fill(Lin(-22, 0, 12, 0, "#3f9a5d", "#1b5a35")); c.FillStyle = "#e23b32";
                    c.FillRect(-8, -26, 6, 28); c.FillRect(-22, -15, 34, 5);
                    foreach (var s in new double[] { -1, 1 }) { Oval(-5 + s * 7, -29, 7, 3.6, s * -.4); Stroke("#e23b32", 2.6); }
                });
            });
        });
    }
}
