using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>Masks of the eaters. They are made up for this scene; signs of the services are never put on them.</summary>
internal sealed partial class Art
{
    private void Plush(double r, double seed, double n, string light, string dark)
    {
        for (double i = 0; i < n; i++)
        {
            double a = H(i + seed) * Tau; double d = Math.Sqrt(H(i * 1.7 + seed)) * r; double x = Math.Cos(a) * d;
            double y = Math.Sin(a) * d; double l = 1.5 + H(i + 3) * 2.2; double b = a + (H(i + 4) - .5) * 1.2;
            c.BeginPath(); c.MoveTo(x, y); c.LineTo(x + Math.Cos(b) * l, y + Math.Sin(b) * l); Stroke(H(i + 7) > .5 ? light : dark, .45);
        }
    }

    private void Ball(double x, double y, double rx, double ry, string[] tones, double n = 700)
    {
        Oval(x + 3, y + 5, rx, ry); Fill("rgba(0,0,0,.45)"); Oval(x, y, rx, ry);
        Fill(Rad(x - rx * .32, y - ry * .4, Math.Max(rx, ry) * 1.55, tones));
        if (n > 0) Push(() =>
        {
            Oval(x, y, rx, ry); c.Clip(); c.Translate(x, y); Plush(Math.Max(rx, ry), 6, n, "rgba(255,255,255,.2)", "rgba(0,0,0,.16)");
        });
    }

    private void Cat()
    {
        Pair(q =>
        {
            Poly([[q * 14, -38], [q * 44, -76], [q * 50, -18]]); Fill(Lin(0, -76, 0, -18, "#a4abb5", "#5b626c"));
            Poly([[q * 24, -40], [q * 41, -63], [q * 43, -28]]); Fill("#e3a0a6");
        });
        Ball(0, 0, 52, 46, ["#c9ced6", "#8b929d", "#434952"]);
        foreach (var x in new double[] { -12, 0, 12 }) Line([[x, -43], [x * .7, -30]], "#4b515b", 4.5);
        Ball(-11, 17, 16, 12, ["#ffffff", "#e7e6e2", "#b5b2ab"], 0); Ball(11, 17, 16, 12, ["#ffffff", "#e7e6e2", "#b5b2ab"], 0);
        Poly([[-6, 1], [6, 1], [0, 8]]); Fill("#d9707c");
        Pair(q =>
        {
            foreach (var y in new double[] { 6, 14, 22 }) Line([[q * 26, y], [q * 68, y * 1.7 - 14]], "rgba(255,255,255,.75)", 1);
        });
    }

    private void Frog()
    {
        Pair(q => Ball(q * 25, -42, 20, 19, ["#a8dd80", "#5fa845", "#2c6424"], 200)); Ball(0, 4, 62, 42, ["#b4e68c", "#62ad47", "#25591e"]);
        Ball(0, 24, 44, 19, ["#eef7c8", "#cfe39a", "#8fae5c"], 0);
        Pair(q =>
        {
            Oval(q * 7, -9, 2, 1.5); Fill("#1e4a18"); Oval(q * 46, 2, 7, 4.5); Fill("rgba(240,130,120,.45)");
        });
        for (double i = 0; i < 9; i++) { Oval(-38 + H(i) * 76, -26 + H(i + 5) * 14, 2 + H(i + 9) * 2.5); Fill("rgba(35,95,28,.45)"); }
    }

    private void Panda()
    {
        Pair(q => Ball(q * 40, -38, 17, 17, ["#55565c", "#242428", "#0c0c0e"], 200)); Ball(0, 0, 54, 48, ["#ffffff", "#ece9e2", "#a5a199"]);
        Pair(q => { Oval(q * 20, -7, 17, 20, q * .5); Fill("#242428"); }); Ball(0, 19, 25, 17, ["#ffffff", "#f3f0ea", "#c9c5bc"], 0);
        Oval(0, 6, 7, 4.5); Fill("#1c1c1f");
    }

    private void Pig()
    {
        Pair(q =>
        {
            Poly([[q * 18, -38], [q * 52, -62], [q * 48, -16]]); Fill(Lin(0, -60, 0, -16, "#e98fa2", "#b85a70"));
        });
        Ball(0, 0, 54, 47, ["#ffd3d9", "#ef9fae", "#a85568"]); Ball(0, 4, 19, 13, ["#ffc0ca", "#e2869a", "#a34d62"], 0);
        Pair(q =>
        {
            Oval(q * 7, 4, 3.4, 5); Fill("#6e2a3b"); Oval(q * 38, 12, 9, 6); Fill("rgba(230,80,110,.35)");
        });
    }

    private void Chicken()
    {
        foreach (var (x, y, k) in new (double, double, double)[] { (-14, -50, 11), (2, -57, 13), (17, -49, 10) }) Ball(x, y, k, k * 1.2, ["#ff7a68", "#d63325", "#7d130c"], 0);
        Pair(q => Ball(q * 9, 41, 9, 14, ["#ff7a68", "#d63325", "#7d130c"], 0)); Ball(0, 0, 49, 48, ["#ffffff", "#f3eee2", "#b3aa97"]);
        Poly([[-27, 14], [0, -7], [27, 14], [0, 38]]); Fill(Lin(0, -7, 0, 38, "#ffd05a", "#e8952b", "#a65a0e"));
    }

    private void Alien()
    {
        Pair(q =>
        {
            Line([[q * 14, -50], [q * 26, -76]], "#3c7a4c", 4); Ball(q * 27, -79, 7, 7, ["#fff6a8", "#e8c93a", "#8f7410"], 0);
        });
        c.BeginPath(); c.MoveTo(0, 54); c.BezierCurveTo(-34, 46, -62, 2, -52, -28); c.BezierCurveTo(-42, -66, 42, -66, 52, -28);
        c.BezierCurveTo(62, 2, 34, 46, 0, 54); c.ClosePath(); Fill(Rad(-16, -30, 96, "#c2f5c4", "#6cc27f", "#23593a"));
        Push(() => { c.Clip(); Plush(66, 4, 700, "rgba(255,255,255,.2)", "rgba(0,40,10,.18)"); }); Oval(0, -40, 9, 7);
        Fill("#b9a3ea"); Oval(0, -40, 4, 4); Fill("#1b1033");
        Pair(q => { Oval(q * 4, 8, 1.4, 2.4); Fill("#245a38"); });
    }

    private void Robot()
    {
        Line([[-54, -30], [-46, -66], [46, -66], [54, -30]], "#59656c", 4); c.BeginPath(); c.MoveTo(-54, -42);
        c.LineTo(54, -42); c.LineTo(43, 50); c.QuadraticCurveTo(0, 58, -43, 50); c.ClosePath();
        Fill(Lin(-54, 0, 54, 0, "#7f8d95", "#e6edf0", "#a5b2b9", "#59656c")); Stroke("#3b454a", 1.5); Box(-58, -47, 116, 10, 4);
        Fill(Lin(0, -47, 0, -37, "#f2f6f8", "#7c8a92"));
        foreach (var y in new double[] { -30, 42 }) for (double i = 0; i < 6; i++) { Oval(-38 + i * 15, y, 2); Fill("#5e6b72"); }
        Box(-34, -28, 68, 28, 8); Fill("#263036");
        Pair(q => { Ball(q * 52, 2, 7, 11, ["#ff9d7c", "#d4512e", "#74240f"], 0); });
        for (double i = 0; i < 5; i++)
        {
            Oval(-28 + H(i) * 60, 30 + H(i + 4) * 14, 3 + H(i + 2) * 4, 2 + H(i + 3) * 2); Fill("rgba(160,80,30,.3)");
        }
    }

    private void Skull()
    {
        Box(-28, 14, 56, 40, 13); Fill(Lin(0, 14, 0, 54, "#efe6d0", "#a99b7c")); Ball(0, -8, 52, 44, ["#fffbee", "#e9dfc6", "#94866a"], 350);
        Pair(q => { Oval(q * 18, -10, 15, 16); Fill(Rad(q * 18, -8, 16, "#0c0906", "#2a241c", "#51472f")); });
        Poly([[-5, 12], [0, 2], [5, 12]]); Fill("#2a241c"); Line([[20, -50], [14, -40], [22, -35], [17, -28]], "rgba(80,65,40,.7)", 1.4);
    }

    private void Pumpkin()
    {
        Box(-6, -66, 13, 26, 4); Fill(Lin(-6, 0, 7, 0, "#8fa04a", "#4c5a1e"));
        foreach (var (x, k) in new (double, double)[] { (-36, 24), (36, 24), (-20, 27), (20, 27), (0, 27) }) Ball(x, 2, k, 45, ["#ffb75a", "#e87f1e", "#97420a"], 0);
        Pair(q => { c.BeginPath(); c.Ellipse(q * 13, 2, 9, 42, 0, 0, Tau); Stroke("rgba(120,50,5,.3)", 1.6); });
    }

    private void Cactus()
    {
        Pair(q =>
        {
            Line([[q * 36, 14], [q * 60, 10], [q * 61, -18 - q * 8]], "#225f38", 19);
            Line([[q * 36, 13], [q * 59, 9], [q * 60, -18 - q * 8]], "#4c9a5c", 14);
        });
        c.BeginPath(); c.RoundRect(-41, -58, 82, 114, 40); Fill(Rad(-14, -34, 96, "#a9e0a0", "#4c9a5c", "#1b4a2b"));
        foreach (var x in new double[] { -26, -9, 9, 26 }) Line([[x, -48 + Math.Abs(x) * .5], [x, 50]], "rgba(20,70,40,.35)", 1.6);
        for (double i = 0; i < 46; i++)
        {
            double x = -36 + H(i) * 72; double y = -46 + H(i + 50) * 94;
            Line([[x, y], [x + (H(i + 7) - .5) * 7, y - 5]], "rgba(250,250,220,.85)", .9);
        }
        for (double i = 0; i < 6; i++)
        {
            double a = i / 6 * Tau; Oval(14 + Math.Cos(a) * 7, -60 + Math.Sin(a) * 6, 5); Fill("#f07ab0");
        }
        Oval(14, -60, 4); Fill("#ffd84f");
    }

    private void Octopus()
    {
        for (double i = 0; i < 6; i++)
        {
            double x = -40 + i * 16; double s = i < 3 ? -1 : 1; c.LineCap = SKStrokeCap.Round; c.BeginPath(); c.MoveTo(x, 30);
            c.BezierCurveTo(x + s * 4, 52, x + s * 20, 56, x + s * 17, 40); Stroke("#6d2a6b", 13); Stroke("#b45fae", 9);
        }
        Ball(0, -10, 52, 54, ["#f0b3e6", "#b45fae", "#592056"]);
        for (double i = 0; i < 7; i++)
        {
            Oval(-30 + H(i + 3) * 62, -52 + H(i + 12) * 22, 2.5 + H(i) * 3.5); Fill("rgba(255,215,250,.35)");
        }
    }

    private void Granny()
    {
        Ball(0, -54, 20, 18, ["#ffffff", "#d3d3da", "#85858f"], 200); Ball(0, -8, 55, 50, ["#fbfbfd", "#cfcfd7", "#7e7e89"]);
        Ball(0, 4, 43, 44, ["#ffe2cc", "#ecbb9a", "#a86c4c"], 0);
        Pair(q =>
        {
            Ball(q * 24, -33, 21, 11, ["#ffffff", "#dadae1", "#94949e"], 120); Oval(q * 27, 14, 9, 6); Fill("rgba(230,95,95,.35)");
            Oval(q * 17, -8, 16, 14.5); Stroke("#7a4a9a", 2.6); Oval(q * 45, 20, 4); Fill("#f3e3b0");
            Line([[q * 34, 2], [q * 39, -1]], "rgba(140,80,50,.5)", 1);
        });
        Line([[-2, -9], [2, -9]], "#7a4a9a", 2.6); Oval(0, 6, 5, 4); Fill("rgba(190,110,80,.6)");
    }

    private void HeadBase(string eater)
    {
        Sprite("head-" + eater, -100, -100, 200, 200, () =>
        {
            if (eater == "shaggy")
            {
                // A ginger shaggy one with round ears.
                foreach (var (n, r1, w, tones, seed) in new (double, double, double, string[], double)[]
                {
                    (46, 74, 8, ["#6b2a12", "#7d3417", "#4f1c0a"], 1),
                    (44, 67, 7, ["#a14a28", "#b75a34", "#7f3517"], 80),
                    (40, 59, 6, ["#c4663f", "#dd8157", "#b05530"], 160),
                })
                    for (double i = 0; i < n; i++) Tuft(i / n * Tau + H(i + seed) * .16, 30, r1 * (.84 + H(i + seed + 9) * .3), w, (H(i + seed + 20) - .5) * .5, tones);
                foreach (var q in new double[] { -1, 1 })
                {
                    Oval(q * 38, -39, 15, 15); Fill(Rad(q * 38 - 4, -44, 24, "#e58d64", "#b9562f", "#6f2a11"));
                    Oval(q * 38, -37, 8, 8.5); Fill(Rad(q * 38, -36, 10, "#f4c3a8", "#c07a5b"));
                }
                Push(() => { c.Blur = 3; Oval(3, 5, 42, 41); Fill("rgba(60,18,5,.55)"); });
                Oval(0, 0, 42, 41); Fill(Rad(-14, -17, 68, "#f3a883", "#d67e55", "#8a4023"));
                Plush(41, 1, 1100, "rgba(255,215,190,.34)", "rgba(95,30,10,.28)");
                for (double i = 0; i < 9; i++) Tuft(-Math.PI / 2 + (i - 4) * .13, 32, 50 + H(i) * 12, 4.5, (i - 4) * .09, ["#dd8157", "#e9986f", "#c4663f"]);
            }
            else if (eater == "monitor")
            {
                // A plush monitor: light case, dark screen.
                foreach (var q in new double[] { -1, 1 })
                {
                    c.LineCap = SKStrokeCap.Round; c.BeginPath(); c.MoveTo(q * 16, -50); c.QuadraticCurveTo(q * 20, -66, q * 32, -72);
                    Stroke("#1c2427", 5); Stroke("#6b777c", 3); Oval(q * 33, -74, 7);
                    Fill(Rad(q * 33 - 2, -77, 11, "#9ff0e6", "#45bcaf", "#1c6a62"));
                }
                Box(-57, -49, 124, 110, 27); Fill("#6f797e");
                // Side of the case.
                Box(-63, -54, 124, 110, 27); Fill(Lin(-60, -54, 60, 56, "#ffffff", "#e4e8ea", "#a9b2b7"));
                Push(() =>
                {
                    Box(-63, -54, 124, 110, 27); c.Clip(); c.Translate(-1, 1);
                    for (double i = 0; i < 5; i++)
                    {
                        c.Save(); c.Translate(-48 + i * 24, -25 + (i % 2) * 52);
                        Plush(44, 10 + i, 420, "rgba(255,255,255,.7)", "rgba(70,85,95,.16)"); c.Restore();
                    }
                });
                Box(-51, -42, 100, 82, 19); Fill("#0c1214"); Box(-49, -40, 96, 78, 17);
                Fill(Rad(-16, -20, 88, "#4b5a61", "#253035", "#11181b"));
                Push(() =>
                {
                    Box(-49, -40, 96, 78, 17); c.Clip(); Plush(62, 5, 1300, "rgba(180,225,225,.13)", "rgba(0,0,0,.35)");
                    c.BeginPath(); c.MoveTo(-49, -10); c.LineTo(-18, -40); c.LineTo(-2, -40); c.LineTo(-49, 8);
                    c.ClosePath(); Fill("rgba(255,255,255,.06)");
                });
                var tones = new[] { "#e8553b", "#edbc52", "#45bcaf" };
                for (double i = 0; i < tones.Length; i++)
                {
                    var q = tones[(int)i];
                    Oval(30 + i * 9, 47.5, 3); Fill(Rad(29 + i * 9, 46.5, 4.5, "#fff", q));
                }

            }
            else if (Draft(eater) is { } draft) draft();
            else
            {
                // A bat: it is meant to hang upside down.
                foreach (var q in new double[] { -1, 1 })
                {
                    c.BeginPath(); c.MoveTo(q * 12, -36); c.QuadraticCurveTo(q * 26, -88, q * 50, -80);
                    c.QuadraticCurveTo(q * 58, -44, q * 42, -20); c.ClosePath();
                    Fill(Lin(q * 10, -80, q * 50, -20, "#7f9be8", "#4562b4", "#22366f")); Stroke("#182750", .8);
                    c.BeginPath(); c.MoveTo(q * 23, -40); c.QuadraticCurveTo(q * 32, -72, q * 45, -70);
                    c.QuadraticCurveTo(q * 49, -46, q * 39, -30); c.ClosePath(); Fill("#e7a5b4");
                }
                Oval(4, 6, 50, 47); Fill("#182750"); Oval(0, 0, 50, 47); Fill(Rad(-16, -20, 78, "#9ab3f5", "#5876cc", "#24387a"));
                Plush(48, 6, 1400, "rgba(215,228,255,.32)", "rgba(15,25,70,.28)");
            }
        });
    }

    private void Eye(double x, double y, double r, Dot look, double lid, string lidColor)
    {
        Oval(x + 1, y + 1.6, r + 1, r + 1); Fill("rgba(0,0,0,.35)");
        Oval(x, y, r); Fill(Rad(x - r * .3, y - r * .4, r * 1.6, "#ffffff", "#f1eee6", "#a9a294"));
        double px = x + look.X * r * .42; double py = y + look.Y * r * .42;
        Oval(px, py, r * .52); Fill(Rad(px, py + r * .15, r * .52, "#7a4a22", "#3a2110", "#140a04")); Oval(px, py, r * .27);
        Fill("#050302");
        Oval(px - r * .2, py - r * .24, r * .15); Fill("#fff"); Oval(px + r * .2, py + r * .2, r * .07); Fill("rgba(255,255,255,.7)");
        if (lid > .01) Push(() =>
        {
            Oval(x, y, r + .5); c.Clip(); c.BeginPath(); double yy = y - r + 2 * r * lid; c.MoveTo(x - r - 2, y - r - 3);
            c.LineTo(x - r - 2, yy - 1.5); c.QuadraticCurveTo(x, yy + 3.5, x + r + 2, yy - 1.5); c.LineTo(x + r + 2, y - r - 3);
            c.ClosePath(); Fill(lidColor); Stroke("rgba(0,0,0,.45)", 1);
        });
        Oval(x, y, r); Stroke("rgba(30,15,8,.55)", .8);
    }

    private void Mouth(double x, double y, double open, string lip, double mess, double chew = 0)
    {
        double rx = 15 + open * 3 + chew * 2; double ry = 2.6 + open * 12;
        if (mess > 0) for (double i = 0; i < 16 * mess; i++)
        {
            double a = H(i + 60) * Tau; double d = 1 + H(i + 61) * .5;
            Oval(x + Math.Cos(a) * rx * d * 1.12, y + 2 + Math.Sin(a) * (ry + 5) * d, 1 + H(i + 62) * 2.6, .8 + H(i + 63) * 2, a);
            Fill(i % 3 != 0 ? "rgba(178,34,16,.85)" : "rgba(214,66,38,.9)");
        }
        Oval(x, y, rx + 3, ry + 3); Fill(lip);
        Push(() =>
        {
            Oval(x, y, rx, ry); c.Clip(); c.FillStyle = Rad(x, y + 3, 20, "#1b0303", "#3d0a08", "#250504");
            c.FillRect(x - 25, y - 25, 50, 50);
            Oval(x, y + ry * .95, rx * .66, ry * .6); Fill(Lin(x, y, x, y + ry, "#e2766c", "#9c3730"));
            c.FillStyle = Lin(x, y - ry, x, y - ry + 6, "#c9c0a8", "#fffbee"); double n = 6; double w = rx * 1.7 / n;
            // Teeth of different width.
            for (double i = 0; i < n; i++)
            {
                c.BeginPath(); c.RoundRect(x - rx * .85 + i * w + .4, y - ry - 2, w - .8, 5 + Math.Min(4, open * 5) + H(i + 5) * 1.6, 1.4);
                c.Fill();
            }
        });
        Push(() =>
        {
            c.BeginPath(); c.Ellipse(x, y, rx + 2.2, ry + 2.2, 0, Math.PI * 1.1, Math.PI * 1.7); Stroke("rgba(255,255,255,.28)", 1.1);
        });
    }
}
