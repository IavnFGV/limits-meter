using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>Arms, hands, clothes and hats.</summary>
internal sealed partial class Art
{
    private void Limb(Dot a, Dot b, double r1, double r2, string[] tones)
    {
        double d = Hypot(b.X - a.X, b.Y - a.Y); double nx = -(b.Y - a.Y) / d; double ny = (b.X - a.X) / d;
        double s = nx * -.6 + ny * -.8 > 0 ? 1 : -1;
        double t = Math.Atan2(ny, nx);
        c.BeginPath(); c.MoveTo(a.X + nx * r1, a.Y + ny * r1); c.LineTo(b.X + nx * r2, b.Y + ny * r2);
        c.Arc(b.X, b.Y, r2, t, t - Math.PI, true); c.LineTo(a.X - nx * r1, a.Y - ny * r1); c.Arc(a.X, a.Y, r1, t - Math.PI, t - Tau, true);
        c.ClosePath();
        double m = r1 * s; Fill(Lin(a.X + nx * m, a.Y + ny * m, a.X - nx * m, a.Y - ny * m, tones[0], tones[1], tones[1], tones[2]));
        Stroke("rgba(20,12,8,.45)", .7);
    }

    private void Folds(Dot a, Dot b, double r, double n = 3)
    {
        double d = Hypot(b.X - a.X, b.Y - a.Y); double ux = (b.X - a.X) / d; double uy = (b.Y - a.Y) / d;
        for (double i = 0; i < n; i++)
        {
            double k = .55 + i * .16; double x = Lerp(a.X, b.X, k); double y = Lerp(a.Y, b.Y, k); double w = r * (.8 - i * .1);
            c.BeginPath(); c.MoveTo(x - uy * w, y + ux * w); c.QuadraticCurveTo(x + ux * 4, y + uy * 4, x + uy * w * .3, y - ux * w * .3);
            Stroke("rgba(0,0,0,.24)", 1.1);
        }
    }

    private void Fist(double side, bool front, bool glove, bool extra)
    {
        string[] t = glove ? Glove : Skin;
        if (!front)
        {
            Box(side > 0 ? -2 : -10, -10, 12, 21, 5.5); Fill(Lin(-8, -8, 8, 10, t[1], t[2])); Stroke("rgba(50,22,10,.6)", .7);
            return;
        }
        double n = extra ? 5 : 4;
        for (double i = 0; i < n; i++)
        {
            double y = -10 + i * (21 / n); var l = Pick(i, 12, 13.5, 13, 10.5, 9);
            Push(() =>
            {
                c.Scale(side, 1); Box(-6.5, y, l, 21 / n + .5, 2.6); Fill(Lin(-6, y, -4, y + 5.4, t[0], t[1], t[2]));
                Stroke("rgba(60,25,12,.65)", .6);
                if (!glove) { Box(-6, y + 1.2, 2.4, 2.4, 1); Fill("rgba(255,232,214,.75)"); }
            });
        }
        Push(() =>
        {
            c.Scale(side, 1); c.Translate(3.5, -8); c.Rotate(-.95); Box(-3, -9, 6, 13, 3); Fill(Lin(-3, 0, 3, 0, t[0], t[1], t[2]));
            Stroke("rgba(60,25,12,.6)", .6);
        });
    }

    private void OpenHand(double side, bool glove, bool extra)
    {
        // The palm is up, the fingers spread.
        string[] t = glove ? Glove : Skin; double n = extra ? 5 : 4;
        for (double i = 0; i < n; i++) At((-6 + i * 12 / (n - 1)) * side, -5, (-.32 + i * .64 / (n - 1)) * side, () =>
        {
            var l = Pick(i, 11, 14, 13.5, 11, 9); Box(-2.3, -l, 4.6, l + 4, 2.3); Fill(Lin(-2, 0, 3, 0, t[0], t[1], t[2]));
            Stroke("rgba(60,25,12,.55)", .6);
        });
        At(8 * -side, 1, -.95 * side, () => { Box(-2.6, -11, 5.2, 14, 2.6); Fill(t[1]); Stroke("rgba(60,25,12,.55)", .6); });
        Box(-8, -7, 16, 16, 6); Fill(Lin(-8, -7, 8, 9, t[0], t[1], t[2])); c.BeginPath(); c.MoveTo(-5, 1);
        c.QuadraticCurveTo(0, -3, 6, -1); Stroke("rgba(110,55,35,.4)", .8);
    }

    private void Torso(Costume wear)
    {
        string[] cloth = LookOf(wear).Cloth;
        string l = cloth[0], m = cloth[1], d = cloth[2];
        if (wear == Costume.Halloween)
        {
            c.BeginPath(); c.MoveTo(74, 262); c.QuadraticCurveTo(70, 190, 100, 176); c.LineTo(84, 128);
            c.QuadraticCurveTo(110, 150, 130, 172); c.LineTo(178, 172); c.QuadraticCurveTo(200, 150, 224, 128);
            c.LineTo(208, 176); c.QuadraticCurveTo(238, 190, 234, 262); c.ClosePath();
            Fill(Lin(84, 130, 220, 250, "#8d2f8f", "#4b1550", "#1c0820")); Stroke("#12040f", 1);
        }
        Box(142, 148, 24, 34, 8); Fill(Lin(142, 0, 166, 0, Skin));
        Push(() => { c.Blur = 1; Oval(155, 156, 15, 8); Fill("rgba(50,18,8,.6)"); });
        c.BeginPath(); c.MoveTo(136, 170); c.BezierCurveTo(118, 174, 102, 176, 94, 190); c.BezierCurveTo(88, 206, 96, 232, 100, 270);
        c.LineTo(208, 270); c.BezierCurveTo(212, 232, 220, 206, 214, 190); c.BezierCurveTo(206, 176, 190, 174, 172, 170);
        c.QuadraticCurveTo(154, 184, 136, 170); c.ClosePath();
        Fill(Lin(100, 170, 210, 262, l, m, m, d)); Stroke("rgba(15,10,8,.6)", .8);
        foreach (var (x0, y0, x1, y1) in new (double, double, double, double)[] { (112, 196, 122, 236), (197, 196, 186, 238), (130, 206, 136, 246), (178, 204, 172, 240) })
        {
            c.BeginPath(); c.MoveTo(x0, y0); c.QuadraticCurveTo((x0 + x1) / 2 + 4, (y0 + y1) / 2, x1, y1);
            Stroke("rgba(0,0,0,.2)", 1.6);
        }
        var collar = (string col, string edge) =>
        {
            foreach (var s in new double[] { -1, 1 })
            {
                c.BeginPath(); c.MoveTo(154 + s * 14, 166); c.LineTo(154 + s * 24, 178); c.LineTo(154 + s * 13, 192);
                c.LineTo(154, 178); c.ClosePath(); Fill(col); Stroke(edge, .8);
            }
        };
        var bib = () =>
        {
            c.BeginPath(); c.MoveTo(138, 176); c.QuadraticCurveTo(154, 187, 170, 176); c.BezierCurveTo(182, 192, 186, 214, 184, 238);
            c.QuadraticCurveTo(170, 243, 156, 237); c.QuadraticCurveTo(140, 244, 124, 237); c.BezierCurveTo(123, 212, 128, 192, 138, 176);
            c.ClosePath(); Fill(Lin(128, 180, 184, 236, "#fffdf5", "#ece6d8", "#b8b0a0")); Stroke("rgba(90,80,65,.5)", .7);
            foreach (var x in new double[] { 140, 155, 169 })
            {
                c.BeginPath(); c.MoveTo(154 + (x - 154) * .5, 186); c.QuadraticCurveTo(x, 206, x + (x - 154) * .4, 236);
                Stroke("rgba(120,108,90,.28)", 1.3);
            }
            for (double i = 0; i < 9; i++) SauceBlob(136 + H(i + 70) * 38, 194 + H(i + 71) * 36, 1 + H(i + 72) * 4, 1 + H(i + 73) * 3, i);
        };
        if (wear == Costume.Santa)
        {
            c.FillStyle = "#17120f"; c.FillRect(95, 238, 118, 12); Box(143, 235, 23, 18, 3); Stroke("#e0b13c", 3);
            Fur([[154, 180], [154, 236]], 7); Fur([[128, 176], [154, 188], [181, 176]], 8);
        }
        else if (wear == Costume.Chef)
        {
            foreach (var s in new double[] { -1, 1 }) for (double i = 0; i < 4; i++)
            {
                Oval(154 + s * 13, 198 + i * 13, 2.3); Fill(Rad(153 + s * 13, 197 + i * 13, 3, "#fff", "#8b9197"));
            }
            c.BeginPath(); c.MoveTo(134, 168); c.QuadraticCurveTo(154, 184, 174, 168); c.LineTo(178, 178);
            c.QuadraticCurveTo(154, 196, 130, 178); c.ClosePath(); Fill(Lin(130, 170, 178, 190, "#e04a35", "#a01d14"));
            c.BeginPath(); c.MoveTo(154, 184); c.LineTo(146, 206); c.LineTo(155, 199); c.LineTo(163, 206);
            c.ClosePath(); Fill("#b72a1c");
        }
        else if (wear == Costume.Space)
        {
            Oval(154, 174, 40, 13); Fill(Lin(114, 170, 194, 176, "#f6f7f8", "#8a9299")); Oval(154, 171, 32, 9);
            Fill("#262c31"); Box(130, 200, 48, 28, 4); Fill("#59636b"); Stroke("#2d3338", 1); var tones = new[] { "#e8702a", "#3fb27f", "#e6c33c", "#4a86d8" };
 for (double i = 0; i < tones.Length; i++)
 {
     var q = tones[(int)i];
     Box(134 + i * 11, 204, 7, 6, 1.5); Fill(q);
 }
  Box(134, 214, 40, 9, 1.5); Fill("#141a1f");
            foreach (var s in new double[] { -1, 1 })
            {
                c.BeginPath(); c.MoveTo(154 + s * 34, 188); c.LineTo(154 + s * 40, 262); Stroke("#e8702a", 5);
            }
        }
        else if (wear == Costume.Halloween)
        {
            collar("#1a141f", "#6d5a80"); c.BeginPath(); c.MoveTo(154, 186); c.LineTo(146, 180); c.LineTo(146, 193);
            c.LineTo(162, 180); c.LineTo(162, 193); c.ClosePath(); Fill("#e07a1f"); bib();
        }
        else { collar(l, d); bib(); }
    }

    private void Fur(Dot[] points, double w)
    {
        c.LineCap = SKStrokeCap.Round;
        for (double j = 1; j < points.Length; j++)
        {
            Dot a = points[(int)j - 1], b = points[(int)j]; double d = Hypot(b.X - a.X, b.Y - a.Y); double n = Math.Max(2, Math.Round(d / 4));
            for (double i = 0; i <= n; i++)
            {
                double x = Lerp(a.X, b.X, i / n); double y = Lerp(a.Y, b.Y, i / n); double r = w * (.75 + H(i + j * 7) * .35);
                Oval(x, y, r); Fill(Rad(x - r * .3, y - r * .4, r * 1.5, "#ffffff", "#ece8e0", "#b8b3ab"));
            }
        }
    }

    private void HatFront(Costume wear, string eater, double t)
    {
        var face = FaceOf(eater);
        double top = face.Top; double sway = Math.Sin(t * 2.4) * 2;
        if (wear == Costume.Santa)
        {
            Sprite("beard-" + eater, -80, -20, 160, 130, () =>
            {
                // Locks go from the cheeks to the tip, the mouth stays open.
                double my = face.Mouth.Y; var shape = (double k) =>
                {
                    c.BeginPath(); c.MoveTo(-41 * k, my - 14); c.BezierCurveTo(-50 * k, my + 22, -30 * k, my + 52 * k, 0, my + 62 * k);
                    c.BezierCurveTo(30 * k, my + 52 * k, 50 * k, my + 22, 41 * k, my - 14);
                    c.BezierCurveTo(30, my - 4, 26, my + 17, 0, my + 18); c.BezierCurveTo(-26, my + 17, -30, my - 4, -41 * k, my - 14);
                    c.ClosePath();
                };
                Push(() => { c.Translate(2, 5); c.Blur = 3; shape(1); Fill("rgba(0,0,0,.45)"); });
                shape(1); Fill(Lin(-30, my, 30, my + 55, "#ffffff", "#ebe7e1", "#b3aca3"));
                c.LineCap = SKStrokeCap.Round;
                for (double i = 0; i < 230; i++)
                {
                    double a = Math.PI * (.02 + .96 * H(i + 2)); double r0 = 20 + H(i + 31) * 24; double x = Math.Cos(a) * r0 * 1.05;
                    double y = my + 1 + Math.Sin(a) * r0; double l = 9 + H(i + 12) * 13; double w = Math.Cos(a) * 5;
                    c.BeginPath(); c.MoveTo(x, y);
                    c.BezierCurveTo(x + w, y + l * .3, x + w * .2 + (H(i) - .5) * 9, y + l * .7, x * .86 + (H(i + 5) - .5) * 7, y + l);
                    Stroke(i % 3 != 0 ? "rgba(255,255,255,.85)" : "rgba(150,140,130,.45)", 1.1 + H(i + 4) * 1.3);
                }
                foreach (var s in new double[] { -1, 1 })
                {
                    c.BeginPath(); c.MoveTo(0, my - 15); c.BezierCurveTo(s * 12, my - 22, s * 26, my - 14, s * 36, my - 1);
                    c.BezierCurveTo(s * 26, my - 4, s * 12, my - 5, 0, my - 10); c.ClosePath();
                    Fill(Lin(0, my - 20, 0, my, "#ffffff", "#cfc9c1"));
                    for (double i = 0; i < 9; i++)
                    {
                        c.BeginPath(); c.MoveTo(s * (2 + i * 2), my - 15 + i * .4);
                        c.QuadraticCurveTo(s * (14 + i * 2), my - 15, s * (22 + i * 1.5), my - 5); Stroke("rgba(150,140,130,.35)", .7);
                    }
                }
            });
            c.BeginPath(); c.MoveTo(-42, top + 8); c.BezierCurveTo(-34, top - 36, 6, top - 50, 34, top - 36);
            c.BezierCurveTo(58, top - 26, 66, top - 4, 68 + sway, top + 24); c.BezierCurveTo(58, top + 2, 50, top - 6, 42, top + 8);
            c.ClosePath(); Fill(Lin(-40, top - 40, 60, top + 10, "#ee5145", "#b81d1f", "#6a0d14")); Stroke("#4d080d", .8);
            c.BeginPath(); c.MoveTo(20, top - 34); c.QuadraticCurveTo(36, top - 16, 40, top); Stroke("rgba(0,0,0,.25)", 2.5);
            Fur([[-44, top + 8], [-20, top + 1], [0, top - 1], [22, top + 1], [44, top + 8]], 9); double x = 69 + sway;
            double y = top + 29;
            for (double i = 0; i < 9; i++)
            {
                double a = i / 9 * Tau; Oval(x + Math.Cos(a) * 5, y + Math.Sin(a) * 5, 5); Fill(Rad(x - 3, y - 4, 15, "#fff", "#c5c0b9"));
            }
        }
        else if (wear == Costume.Halloween)
        {
            Oval(3, top + 10, 68, 12, -.05); Fill("#07050a"); Oval(0, top + 7, 68, 12, -.05);
            Fill(Lin(-60, top, 60, top + 14, "#57466b", "#2a2036", "#100b16"));
            c.BeginPath(); c.MoveTo(-33, top + 6); c.BezierCurveTo(-22, top - 14, -14, top - 32, 4, top - 42);
            c.LineTo(34 + sway, top - 38); c.BezierCurveTo(22, top - 26, 28, top - 12, 34, top + 5);
            c.QuadraticCurveTo(0, top + 15, -33, top + 6); c.ClosePath(); Fill(Lin(-30, top - 40, 34, top, "#63517a", "#2f243d", "#120c19"));
            Stroke("#0a070d", .8);
            c.BeginPath(); c.MoveTo(-32, top + 4); c.QuadraticCurveTo(0, top + 13, 33, top + 3); c.LineTo(29, top - 8);
            c.QuadraticCurveTo(0, top + 1, -27, top - 7); c.ClosePath(); Fill(Lin(-30, 0, 30, 0, "#f29a35", "#c25d10"));
            Box(-7, top - 5, 14, 12, 2); Stroke("#ffe08a", 2.4);
        }
        else if (wear == Costume.Chef)
        {
            foreach (var (x, y, r) in new (double, double, double)[] { (-26, -21, 19), (0, -30, 23), (27, -21, 19), (-10, -16, 18), (14, -14, 18) })
            {
                Oval(x, top + y, r); Fill(Rad(x - 7, top + y - 9, r * 1.7, "#ffffff", "#eceef0", "#a9afb5"));
            }
            Box(-34, top - 14, 68, 24, 4); Fill(Lin(-34, 0, 34, 0, "#ffffff", "#e6e9eb", "#a0a7ad"));
            for (double i = -4; i < 5; i++)
            {
                c.BeginPath(); c.MoveTo(i * 7.4, top - 12); c.LineTo(i * 7.4, top + 8); Stroke("rgba(90,100,110,.25)", 1);
            }
            double my = face.Mouth.Y - 13;
            foreach (var s in new double[] { -1, 1 })
            {
                c.BeginPath(); c.MoveTo(0, my); c.BezierCurveTo(s * 10, my - 7, s * 18, my + 7, s * 30, my - 5);
                c.BezierCurveTo(s * 24, my + 14, s * 8, my + 8, 0, my + 3); c.ClosePath();
                Fill(Lin(0, my - 6, 0, my + 8, "#5b3a22", "#1f0f06"));
            }
        }
        else if (wear == Costume.Space)
        {
            Oval(0, 6, 92, 88); Fill(Rad(-20, -20, 130, "rgba(190,230,255,.03)", "rgba(170,215,255,.07)", "rgba(150,205,255,.3)"));
            Stroke("rgba(215,240,255,.75)", 1.8);
            c.LineCap = SKStrokeCap.Round; c.BeginPath(); c.Ellipse(0, 6, 80, 76, 0, Math.PI * 1.08, Math.PI * 1.42);
            Stroke("rgba(255,255,255,.65)", 5); c.BeginPath(); c.Ellipse(0, 6, 80, 76, 0, Math.PI * 1.46, Math.PI * 1.5);
            Stroke("rgba(255,255,255,.65)", 5); c.BeginPath(); c.Ellipse(0, 6, 82, 78, 0, .2, .7); Stroke("rgba(255,255,255,.22)", 3);
        }
        else if (wear == Costume.Birthday)
        {
            c.BeginPath(); c.MoveTo(-34, top + 14); c.QuadraticCurveTo(-46, 30, -14, 48); Stroke("rgba(255,255,255,.55)", .8);
            At(-6, top + 6, -.14, () =>
            {
                Poly([[-23, 2], [2, -44], [25, 2]]); Fill(Lin(-22, 0, 24, 0, "#6bd0e8", "#2f8fc4", "#17507a"));
                Push(() =>
                {
                    Poly([[-23, 2], [2, -44], [25, 2]]); c.Clip();
                    for (double i = 0; i < 5; i++)
                    {
                        c.BeginPath(); c.MoveTo(-30, -2 - i * 11); c.LineTo(30, -14 - i * 11); Stroke(i % 2 != 0 ? "#ffe36b" : "#f2688f", 4);
                    }
                });
                c.BeginPath(); c.Ellipse(1, 2, 24, 4.5, 0, 0, Math.PI); Stroke("#ffe9a3", 2.5);
                for (double i = 0; i < 11; i++)
                {
                    double a = i / 11 * Tau; c.BeginPath(); c.MoveTo(2, -44); c.LineTo(2 + Math.Cos(a) * 9, -44 + Math.Sin(a) * 8);
                    Stroke(Pick(i % 3, "#ffe36b", "#f2688f", "#8ff0c0"), 2);
                }
            });
        }
    }
}
