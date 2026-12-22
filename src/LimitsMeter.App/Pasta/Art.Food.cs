using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>Pasta, sauce and the bottle.</summary>
internal sealed partial class Art
{
    private void Nest(double x, double y, double rx, double ry, string kind, double n, double seed = 0)
    {
        Oval(x, y + ry * .15, rx * .95, ry * .9); Fill(kind == "dry" ? "#8d7a48" : "#a3661d");
        for (double i = 0; i < n; i++)
        {
            double k = i / n; double a = H(i + seed) * Tau; double d = Math.Sqrt(H(i + seed + 50)) * (1 - k * .35);
            double px = x + Math.Cos(a) * rx * .62 * d; double py = y + Math.Sin(a) * ry * .62 * d - k * ry * .28;
            double r = rx * (.24 + H(i + 9 + seed) * .24); double s = H(i + 21 + seed) * Tau;
            Strand(() => c.Ellipse(px, py, r, r * ry / rx * 1.15, H(i + 33) * .8 - .4, s, s + 2.6 + H(i + 5) * 2.4), kind, Clamp(rx / 13, 1.4, 2.6));
        }
    }

    private void SauceBlob(double x, double y, double rx, double ry, double seed = 0)
    {
        c.BeginPath();
        for (double i = 0; i <= 24; i++)
        {
            double a = i / 24 * Tau; double k = 1 + .1 * Math.Sin(a * 3 + seed) + .07 * Math.Sin(a * 5 + seed * 2);
            c.LineTo(x + Math.Cos(a) * rx * k, y + Math.Sin(a) * ry * k);
        }
        c.ClosePath(); Fill(Lin(x, y - ry, x, y + ry, "#e2432a", "#b3200f", "#7d1208"));
        Push(() =>
        {
            c.Alpha *= .55; Oval(x - rx * .35, y - ry * .42, rx * .3, ry * .13, -.2); Fill("#ffb9a2");
        });
    }

    private void Drop(double x, double y, double r)
    {
        c.BeginPath(); c.MoveTo(x, y - r * 2); c.BezierCurveTo(x + r * .4, y - r, x + r, y - r * .5, x + r, y);
        c.Arc(x, y, r, 0, Math.PI); c.BezierCurveTo(x - r, y - r * .5, x - r * .4, y - r, x, y - r * 2); Fill("#c22a16");
        Oval(x - r * .3, y - r * .1, r * .22, r * .3); Fill("#ff9d86");
    }

    private void Hanging(double x, double y, double n, double len, string kind, double t, double seed = 0)
    {
        for (double i = 0; i < n; i++)
        {
            double xx = x + (i - (n - 1) / 2) * 3.1; double l = len * (.55 + H(i + seed) * .6); double w = Math.Sin(t * 5 + i) * 2.5;
            Strand(() =>
            {
                c.MoveTo(xx, y); c.BezierCurveTo(xx - 5, y + l * .35, xx + 6 + w, y + l * .6, xx - 2 + w, y + l);
            }, kind, 2.4);
        }
    }

    private void RainOf(double u, double w, double h, double n)
    {
        for (double i = 0; i < n; i++)
        {
            double y = -40 + (u * 1.9 - H(i) * .8) * (h + 110); double x = 10 + H(i + 3) * (w - 20);
            if (y < -30 || y > h + 20) continue;
            At(x, y, H(i + 5) * 6 + u * 5, () =>
            {
                if (i % 5 == 0) Nest(0, 0, 11, 9, "plain", 8, i); else Strand(() => { c.MoveTo(-13, 0); c.BezierCurveTo(-5, -9, 5, 9, 13, 0); }, "plain", 2.6);
            });
        }
    }

    /// <param name="veil">How much the sauce is darkened, 0 to 1.</param>
    private void KetchupBottle(double x, double y, double level, bool up = false, double veil = 0)
    {
        Push(() =>
        {
            c.Translate(x, y);
            if (up) c.Translate(0, 78);
            // The body is from -56 to 0, the spout ends at -78.
            var body = () =>
            {
                c.BeginPath(); c.MoveTo(-17, -3); c.QuadraticCurveTo(-17, 0, -13, 0); c.LineTo(13, 0); c.QuadraticCurveTo(17, 0, 17, -3);
                c.LineTo(17, -42); c.BezierCurveTo(17, -52, 9, -54, 8, -59); c.LineTo(-8, -59); c.BezierCurveTo(-9, -54, -17, -52, -17, -42);
                c.ClosePath();
            };
            body(); Fill(Lin(-17, 0, 17, 0, "rgba(255,235,225,.30)", "rgba(255,220,210,.10)", "rgba(255,220,210,.22)"));
            Push(() =>
            {
                body(); c.Clip();
                if (level > 0)
                {
                    double h = 58 * level;
                    if (up)
                    {
                        c.FillStyle = Lin(-17, 0, 17, 0, "#8d150a", "#dd3a20", "#c22a14", "#7d1208"); c.FillRect(-20, -59, 40, h);
                        Oval(0, -59 + h, 17, 2.2); Fill("#ef6a4b");
                    }
                    else
                    {
                        c.FillStyle = Lin(-17, 0, 17, 0, "#8d150a", "#dd3a20", "#c22a14", "#7d1208"); c.FillRect(-20, -h, 40, h + 1);
                        Oval(0, -h, 17, 2.6); Fill("#ef6a4b");
                    }
                }
                for (double i = 0; i < 6; i++)
                {
                    c.BeginPath(); c.Ellipse(-9 + H(i + 80) * 18, -10 - H(i + 81) * 44, 1.4, 3, 0, 0, Tau);
                    Fill("rgba(170,30,15,.4)");
                }
                if (veil > 0) { c.FillStyle = Rgba(8, 12, 15, veil); c.FillRect(-20, -60, 40, 62); }
            });
            body(); Stroke("rgba(255,240,232,.8)", 1.3); c.LineCap = SKStrokeCap.Round; c.BeginPath(); c.MoveTo(-12.5, -8);
            c.LineTo(-12.5, -40); Stroke("rgba(255,255,255,.6)", 2.2);
            Box(-10, -65, 20, 7, 2); Fill(Lin(-10, 0, 10, 0, "#ff6a4e", "#c92a16", "#7c1409"));
            Poly([[-5, -65], [-1.8, -78], [1.8, -78], [5, -65]]); Fill(Lin(-5, 0, 5, 0, "#ff7f64", "#c92a16", "#7c1409"));
        });
    }
}
