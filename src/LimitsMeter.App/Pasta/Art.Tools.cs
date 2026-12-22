using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>What he eats with. The working end is at (0, 0), the handle goes down.</summary>
internal sealed partial class Art
{
    private void Fork(Held o)
    {
        double n = o.Finger ? 5 : 4;
        for (double i = 0; i < n; i++) { double x = -6 + i * 12 / (n - 1); Box(x - 1, -8, 2, 20, 1); Fill(Metal(7)); }
        c.BeginPath(); c.MoveTo(-7, 9); c.QuadraticCurveTo(-7, 21, -2, 25); c.LineTo(-2, 34); c.LineTo(2, 34);
        c.LineTo(2, 25); c.QuadraticCurveTo(7, 21, 7, 9); c.ClosePath(); Fill(Metal(7)); Stroke("rgba(40,48,55,.5)", .5);
        c.BeginPath(); c.MoveTo(-1.8, 30); c.LineTo(-3.6, 76); c.QuadraticCurveTo(0, 82, 3.6, 76); c.LineTo(1.8, 30);
        c.ClosePath(); Fill(Metal(4)); Stroke("rgba(40,48,55,.5)", .5);
    }

    private void Chopsticks(Held o)
    {
        double[] sticks = o.Finger ? [-.09, .05, .19] : [-.07, .08];
        foreach (var a in sticks) At(0, 0, a, () =>
        {
            c.BeginPath(); c.MoveTo(-1, -5); c.LineTo(-2.4, 88); c.LineTo(2.4, 88); c.LineTo(1, -5); c.ClosePath();
            Fill(Lin(-2, 0, 2, 0, "#d8553c", "#8f1f16")); Stroke("rgba(40,8,4,.6)", .5); c.FillStyle = "#e8bf52";
            c.FillRect(-2.4, 74, 4.8, 3);
        });
    }

    private void Ladle(Held o)
    {
        Box(-2.2, 8, 4.4, 92, 2); Fill(Metal(3)); Stroke("rgba(40,48,55,.5)", .5);
        At(0, 0, -o.Angle, () =>
        {
            c.BeginPath(); c.MoveTo(-18, -3); c.BezierCurveTo(-17, 20, 17, 20, 18, -3); c.ClosePath();
            Fill(Lin(-18, 0, 18, 8, "#f2f6f9", "#aab5bd", "#59646c")); Oval(0, -3, 18, 5.5); Fill("#77828b");
            if (o.Load > .02)
            {
                Oval(0, -2.6, 16.5 * o.Load, 4.6 * o.Load); Fill(Lin(0, -7, 0, 3, "#ec5337", "#a81c0d")); Oval(-5, -4, 4, 1);
                Fill("rgba(255,205,190,.7)");
            }
            Stroke("rgba(255,255,255,.3)", .8);
        });
    }

    private void Wrench(Held o)
    {
        c.BeginPath(); c.MoveTo(-5, 18); c.LineTo(-4.5, 78); c.Arc(0, 82, 8, Math.PI * .8, Math.PI * .2, true);
        c.LineTo(5, 18); c.ClosePath(); Fill(Lin(-6, 0, 6, 0, "#e5ebef", "#97a3ac", "#4d5860")); Stroke("#39424a", .7);
        c.BeginPath(); c.MoveTo(-6, -7); c.BezierCurveTo(-18, -4, -18, 18, -5, 22); c.LineTo(5, 22); c.BezierCurveTo(18, 18, 18, -4, 6, -7);
        c.LineTo(6, 6); c.LineTo(0, 10); c.LineTo(-6, 6); c.ClosePath(); Fill(Lin(-15, 0, 15, 0, "#f0f5f8", "#98a4ad", "#4a555d"));
        Stroke("#39424a", .7); Box(-1.7, 30, 3.4, 34, 1.6); Fill("rgba(40,50,58,.35)");
    }

    private void Pitchfork(Held o)
    {
        Box(-3.4, 32, 6.8, 120, 3); Fill(Wood(4)); Stroke("rgba(40,20,5,.5)", .6); c.LineCap = SKStrokeCap.Round; c.BeginPath();
        c.MoveTo(-18, 6); c.QuadraticCurveTo(-18, 26, 0, 28); c.QuadraticCurveTo(18, 26, 18, 6); Stroke("#3f484f", 5);
        Stroke("#aab5bd", 3);
        foreach (var x in new double[] { -18, -6, 6, 18 })
        {
            c.BeginPath(); c.MoveTo(x, Math.Abs(x) > 10 ? 8 : 25); c.LineTo(x * .92, -14); Stroke("#3f484f", 4.2);
            Stroke("#c3ccd3", 2.4);
        }
        Box(-4.5, 26, 9, 14, 2); Fill(Metal(5));
    }

    private void Plunger(Held o)
    {
        Box(-3, 20, 6, 84, 3); Fill(Wood(4)); Stroke("rgba(40,20,5,.5)", .6); c.BeginPath(); c.MoveTo(-19, 0);
        c.BezierCurveTo(-20, 18, -8, 16, -6, 27); c.LineTo(6, 27); c.BezierCurveTo(8, 16, 20, 18, 19, 0); c.ClosePath();
        Fill(Lin(-18, 0, 18, 0, "#e2604a", "#a92b1f", "#560f0b")); Stroke("#3e0906", .7); Oval(0, 0, 19, 5);
        Fill("#6b140e"); Stroke("#d2523f", 1.4);
    }

    private void Racket(Held o)
    {
        c.BeginPath(); c.MoveTo(-9, 41); c.LineTo(-2.5, 62); c.MoveTo(9, 41); c.LineTo(2.5, 62); Stroke("#c23a2c", 3.4);
        Box(-3.6, 60, 7.2, 40, 3); Fill(Lin(-4, 0, 4, 0, "#4a4a52", "#1c1c20"));
        Push(() =>
        {
            Oval(0, 16, 21, 28); c.Clip();
            for (double i = -5; i <= 5; i++)
            {
                c.BeginPath(); c.MoveTo(i * 4.4, -14); c.LineTo(i * 4.4, 46); c.MoveTo(-24, 16 + i * 5.4);
                c.LineTo(24, 16 + i * 5.4); Stroke("rgba(245,245,230,.8)", .7);
            }
        });
        Oval(0, 16, 21, 28); Stroke("#7d1b12", 5); Stroke("#e0513f", 3.2);
    }

    private void Rake(Held o)
    {
        Box(-2.8, 34, 5.6, 110, 2.5); Fill(Wood(4)); c.LineCap = SKStrokeCap.Round;
        for (double i = -4; i <= 4; i++)
        {
            c.BeginPath(); c.MoveTo(0, 40); c.LineTo(i * 6, 2); c.QuadraticCurveTo(i * 6.6, -5, i * 6 - 1, -8);
            Stroke("#2c5a37", 2.8); Stroke("#69b57b", 1.5);
        }
        c.BeginPath(); c.MoveTo(-14, 18); c.QuadraticCurveTo(0, 12, 14, 18); Stroke("#3a7a4a", 2); Box(-4, 32, 8, 13, 2);
        Fill(Metal(5));
    }

    private void CandyCane(Held o)
    {
        var d = () => { c.BeginPath(); c.MoveTo(0, 92); c.LineTo(0, 14); c.BezierCurveTo(0, -12, -26, -10, -23, 10); };
        c.LineCap = SKStrokeCap.Round; d(); Stroke("#7b1013", 9); Stroke("#fdfaf5", 7.6);
        Push(() => { c.Dash = [6, 8]; c.LineCap = SKStrokeCap.Butt; d(); Stroke("#d2262a", 7.6); });
        Push(() => { c.Translate(-1.8, 0); d(); Stroke("rgba(255,255,255,.6)", 1.1); });
    }

    private void Broom(Held o)
    {
        Box(-2.8, 38, 5.6, 110, 2.5); Fill(Wood(4)); c.BeginPath(); c.MoveTo(-5, 44); c.BezierCurveTo(-18, 26, -20, 8, -17, -12);
        c.LineTo(17, -12); c.BezierCurveTo(20, 8, 18, 26, 5, 44); c.ClosePath(); Fill(Lin(-18, 0, 18, 0, "#e2b45a", "#a8742a", "#5e3b10"));
        for (double i = 0; i < 26; i++)
        {
            double x = -16 + H(i + 6) * 32; c.BeginPath(); c.MoveTo(x * .25, 40); c.QuadraticCurveTo(x * 1.05, 20, x, -14 - H(i) * 5);
            Stroke(i % 2 != 0 ? "#f0cd80" : "#6b4413", .9);
        }
        Box(-9, 26, 18, 4, 2); Fill("#a3261c");
    }
}
