using LimitsMeter.Core;
using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>The main part of the card: the numbers on the left, the two vessels one above the other. Sauce drips on the fork, the fork takes from the bowl.</summary>
internal sealed partial class Art
{
    private const string Low = "#ff9184", Light = "#f7efdf", Dim = "#c3b59f", Amber = "#ffc45c", Good = "#b9dca6", Shade = "#05080a";
    private const double SpoutX = 237, SpoutY = 142, SpoutWide = 2.2, SpoutTall = 1.22, BowlX = 233, BowlY = 262, BowlSize = 1.38;
    private const double Bottom = Card.Height - Card.Footer, DeskY = 235, Lift = 44, Holder = SpoutY - 20 * SpoutTall; // Where the line with the forecast begins; the table; what holds the bottle.
    private const double Whole = 206; // Room for the numbers with their tenths, when there is an edge and not a vessel after them.
    private const double Edge = 156, Words = 187; // The hand is never drawn to the left of the first; the numbers stand before the vessels and end at the second.
    private static readonly Dictionary<Service, SKPath> Signs = LimitModel.Services.ToDictionary(service => service, service => SKPath.ParseSvgPathData(Logos.Outline(service)));

    public void Table(Card card, Frame f, double scale)
    {
        c.Save();
        c.Scale(scale, scale);
        c.FillStyle = Mix("#07090b", card.Color, .16);
        c.FillRect(Card.Table, 0, Card.Width - Card.Table, Card.Header);
        c.Save();
        c.BeginPath();
        c.Rect(0, 0, Card.Table, Card.Height);
        c.Clip();
        Side(card, f);
        Numbers(card, f);
        c.Restore();
        Note(card, f, 0, Card.Width, Bottom);
        Header(card, f, 200, Card.Table, Card.Width);
        c.Restore();
    }

    /// <summary>Two groups of limits: the left table, the film and the same table in a mirror. The numbers are not mirrored.</summary>
    public void Wide(Card own, Card other, Frame left, Frame right, double scale)
    {
        const double second = Card.Width; // Where the right table begins.
        c.Save();
        c.Scale(scale, scale);
        c.FillStyle = Mix("#07090b", own.Color, .16);
        c.FillRect(0, 0, Card.Wide, Card.Header);
        Half(0, own, left, () => Side(own, left));
        Half(second, other, right, () => { c.Translate(Card.Table, 0); c.Scale(-1, 1); Side(other, right); });
        Push(() => { c.Translate(0, Card.Lift); Numbers(own, left); });
        Push(() => { c.Translate(second + Card.Table - Whole, Card.Lift); Numbers(other, right); });
        Name(LimitModel.OwnGroup, 12, left);
        Name(LimitModel.OtherGroup, second + Card.Table - Whole + 14, right);
        Note(own, left, 0, Card.Wide / 2, Bottom + Card.Lift, other.Note);
        Note(other, right, Card.Wide / 2, Card.Wide / 2, Bottom + Card.Lift, own.Note);
        c.FillStyle = Clear(own.Color, .7);
        c.FillRect(Card.Wide / 2 - 1, Bottom + Card.Lift, 2, Card.Footer);
        Header(own, Works(left) ? left : right, (Card.Wide - 270) / 2, Card.Wide, Card.Wide);
        c.Restore();

        void Half(double x, Card card, Frame f, Action draw) => Push(() =>
        {
            c.BeginPath();
            c.Rect(x, 0, Card.Table, Card.Tall);
            c.Clip();
            c.FillStyle = Mix("#0e1417", card.Color, .24);
            c.FillRect(x, 0, Card.Table, Card.Lift + 1);
            c.Translate(x, Card.Lift);
            draw();
        });

        void Name(string text, double x, Frame f)
        {
            var size = Math.Min(27, 27 * 172 / c.Measure(text, 27, 800));
            Glow(text, x, 31, size, own.Color, Works(f) ? .9 : .45, 800);
            c.Text(text, x, 31, size, Mix(own.Color, "#ffffff", Works(f) ? .9 : .65), 0, 800);
        }
    }

    private void Side(Card card, Frame f)
    {
        Vessels(card, f);
        // The food keeps its own colors; only under the percents it is quiet.
        var shade = Mix("#0e1417", card.Color, .24); // The same as the ground there, or its edge would be seen.
        c.FillStyle = Lin(160, 0, 216, 0, Clear(shade, .8), Clear(shade, .72), Clear(shade, 0));
        c.FillRect(160, 0, 56, Bottom);
        c.FillStyle = Clear(shade, .8);
        c.FillRect(Edge, 0, 160 - Edge, Bottom);
    }

    /// <summary>Whose limits these are is seen at once: the name shines as a neon sign, and it breathes while the service works.</summary>
    /// <param name="x">Of the sign. The other two: how far its light falls below the header and in it.</param>
    private void Header(Card card, Frame f, double x, double below, double across)
    {
        const double y = 9, wide = 270, tall = 39, middle = y + tall / 2; // It begins over the vessels, which stand lower.
        var works = Works(f);
        var beat = works ? Beat(f, 2) : 0;
        c.BeginPath(); // The light falls on the vessels but not on the film: that is drawn by itself.
        c.Rect(0, 0, across, Card.Header);
        if (below < across) c.Rect(0, Card.Header, below, 14);
        c.Clip();
        Box(x, y, wide, tall, 10);
        Fill(Mix("#07090b", card.Color, .16));
        var strength = works ? .7 + .3 * beat : .45;
        Push(() =>
        {
            c.Alpha = strength;
            Sprite($"frame {card.Color} {x}", x - 14, 0, wide + 24, 64, () =>
            {
                Box(x, y, wide, tall, 10);
                Fill(Clear(card.Color, .22));
                c.Blur = 4;
                Stroke(card.Color, 6);
                c.Blur = 2;
                Stroke(card.Color, 4);
            });
        });
        Box(x, y, wide, tall, 10);
        Stroke(Mix(card.Color, "#ffffff", works ? .35 + .45 * beat : .15), 2.4);
        var part = Math.Min(1, (wide - 14) / (38 + c.Measure(card.Name, 37, 800))); // The sign and the name become smaller together.
        var (sign, size) = (31 * Math.Max(part, .85), 37 * Math.Min(part, (wide - 14 - 38 * Math.Max(part, .85)) / c.Measure(card.Name, 37, 800)));
        var left = x + (wide - sign * 38 / 31 - c.Measure(card.Name, size, 800)) / 2;
        var ink = Mix(card.Color, "#ffffff", works ? .75 + .25 * beat : .65);
        Push(() =>
        {
            c.Translate(left, middle - sign / 2);
            c.Scale(sign / Logos.Side, sign / Logos.Side);
            c.FillStyle = ink;
            c.DrawPath(Signs[card.Service]);
        });
        left += sign * 38 / 31;
        Glow(card.Name, left, middle + size * .35, size, card.Color, strength, 800);
        c.Text(card.Name, left, middle + size * .35, size, ink, 0, 800);
    }

    /// <summary>The frame around the whole card, on whole pixels: it is drawn many times over itself.</summary>
    public void Border(string color, int width, int height, double scale)
    {
        var line = Math.Max(1, Math.Round(5 * scale));
        c.FillStyle = color;
        c.FillRect(0, 0, line, height);
        c.FillRect(width - line, 0, line, height);
        c.FillRect(0, height - line, width, line);
        c.FillRect(0, 0, width, line);
    }

    /// <summary>A wide soft light and a narrow bright one behind the letters. Blurring is slow, so it is done once for every text.</summary>
    private void Glow(string text, double x, double y, double size, string color, double strength, int weight)
    {
        const double room = 30;
        var (width, height) = (c.Measure(text, size, weight) + 2 * room, size + 2 * room);
        Push(() =>
        {
            c.Alpha = strength;
            c.Translate(x, y);
            Sprite($"glow {text} {size:0.0} {color}", -room, -size - room + size * .2, width, height, () =>
            {
                c.Blur = 10;
                c.Text(text, 0, 0, size, color, 0, weight);
                c.Text(text, 0, 0, size, color, 0, weight);
                c.Blur = 3.5;
                c.Text(text, 0, 0, size, color, 0, weight);
            });
        });
    }

    private static bool Works(Frame f) => f.State is State.Eats or State.LowWeek or State.LowShort;
    private static double Beat(Frame f, double seconds) => .5 - .5 * Math.Cos(f.Time / seconds * Tau);

    private static string Mix(string from, string to, double part)
    {
        var (a, b) = (Ink.Parse(from), Ink.Parse(to));
        return $"#{One(a.Red, b.Red):x2}{One(a.Green, b.Green):x2}{One(a.Blue, b.Blue):x2}";
        byte One(byte x, byte y) => (byte)Math.Round(x + (y - x) * part);
    }

    private static string Clear(string color, double alpha) =>
        Ink.Parse(color) is var ink ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"rgba({ink.Red},{ink.Green},{ink.Blue},{alpha:0.00})") : color;

    private void Vessels(Card card, Frame f)
    {
        var (known, u, tool, wear) = (card.Data.Known, f.Part, f.Tool, f.Costume);
        var eats = f.Pose == Pose.Eats;
        var (week, hours) = ((card.Week ?? 0) / 100, (card.Short ?? 0) / 100);
        var ground = Mix("#0e1417", card.Color, .24);
        c.FillStyle = Lin(0, 0, 0, 260, ground, Mix("#182023", card.Color, .24));
        c.FillRect(0, 0, Card.Table, Card.Height);
        Over(() => Sprite("desk-" + wear, 0, 214, Card.Table, 56, () => Desk(wear), DeskY));
        if (f.UpsideDown) Over(() => Sprite("desk-" + wear, 0, 214, Card.Table, 56, () => Desk(wear), DeskY + 56)); // Up to the edge.
        c.FillStyle = Lin(0, 0, Words + 10, 0, ground, ground, ground, ground, Clear(ground, 0)); // An even ground under the numbers.
        c.FillRect(0, 0, Words + 10, Bottom);
        Over(() =>
        {
            if (f.State == State.Stale) c.Alpha = .55;
            if (!known) c.Alpha = .45;
            Decor(wear, 187, 250); // Behind the bowl, clear of the words.
            c.BeginPath();
            c.Rect(Edge, 0, Card.Table - Edge, Card.Height);
            c.Clip();
            var pour = eats && hours > .001 && tool != Tool.Bottle && u is > .3 and < .41 ? Math.Sin((u - .3) / .11 * Math.PI) : 0;
            var shake = eats && tool == Tool.Bottle ? Math.Sin(f.Time * 26) * .04 : 0;
            var dig = eats && tool != Tool.Bottle && u is > .15 and < .3 ? Math.Sin((u - .15) / .15 * Math.PI) : 0;
            // What is being taken now lights up: the pasta under the tool, then the sauce.
            var pull = eats && tool is not (Tool.Bottle or Tool.Ladle) && week > .004 && u is > .13 and < .37 ? Math.Sin((u - .13) / .24 * Math.PI) : 0;
            double top = BowlY - (4 + 58 * week) * BowlSize, rim = BowlY - 62 * BowlSize;
            Bowl(Math.Max(0, week - dig * .012), Rules.Even(card.Data.WeekLeft, Rules.WeekMinutes), card.Data.Week, () =>
            {
                Shine(BowlX, top, 62, "#ffd257", pull);
                if (f.Event == Happening.RefillWeek) Push(() =>
                {
                    c.BeginPath();
                    c.Rect(BowlX - 58, SpoutY, 116, Math.Max(0, top - SpoutY + 6));
                    c.Clip();
                    c.Translate(BowlX - 65, SpoutY);
                    RainOf(u, 130, 120, 22);
                });
                if (eats) Scoop(f, BowlX, rim, top);
            });
            if (pour > .05)
            {
                c.LineCap = SKStrokeCap.Round;
                Push(() =>
                {
                    c.Blur = 7;
                    c.BeginPath();
                    c.MoveTo(SpoutX, SpoutY - 4);
                    c.LineTo(SpoutX, rim - 12);
                    Stroke(Clear("#ff5a2a", .6 * pour), 16);
                });
                Shine(SpoutX, rim - 10, 34, "#ff5a2a", pour); // Where it falls.
                foreach (var (ink, width, dx) in new (string, double, double)[] { ("#7d1208", 7, 0), ("#d8341b", 5, 0), ("rgba(255,185,165,.7)", 1.2, -1.2) })
                {
                    c.BeginPath();
                    c.MoveTo(SpoutX + dx, SpoutY - 2);
                    c.LineTo(SpoutX + dx + Math.Sin(f.Time * 20) * .8, rim - 12);
                    Stroke(ink, width * (.5 + .5 * pour));
                }
            }
            c.FillStyle = "#4a555b"; // The holder takes the bottle by its cap and hides neither the level nor the mark.
            c.FillRect(SpoutX, Holder, Card.Table - SpoutX, 6);
            c.FillStyle = "#6c7980";
            c.FillRect(SpoutX, Holder, Card.Table - SpoutX, 2);
            Shine(SpoutX, SpoutY - 48 * SpoutTall, 74, "#ff4a20", pour);
            At(SpoutX, SpoutY, Math.PI + shake, () =>
            {
                c.Scale(SpoutWide * (1 - pour * .06), SpoutTall);
                KetchupBottle(0, 0, Math.Max(0, hours - pour * .008), true);
                if (card.Data.Short != null && Rules.Even(card.Data.ShortLeft, Rules.ShortMinutes) is { } plan)
                    Even(v => 9 + 8 * Math.Min(1, v / .2), v => 19 + 58 * v, hours, plan / 100, Rules.BalanceOf(card.Data.Short, plan)!.Value.Fits, SpoutTall / SpoutWide);
            });
            Box(SpoutX - 23, Holder - 2, 46, 10, 3);
            Fill(Lin(0, Holder - 2, 0, Holder + 8, "rgba(150,165,173,.95)", "rgba(70,82,89,.95)"));
        });

        // No gravity: all the vessels are upside down, the numbers stay straight.
        void Over(Action draw) => Push(() =>
        {
            if (f.UpsideDown) { c.Translate(0, Bottom + Lift); c.Scale(1, -1); }
            draw();
        });
    }

    /// <summary>A round light added to what is under it.</summary>
    private void Shine(double x, double y, double radius, string color, double strength)
    {
        if (strength < .02) return;
        Push(() =>
        {
            c.Blend = SKBlendMode.Screen;
            c.FillStyle = Rad(x, y, radius, Clear(color, .5 * strength), Clear(color, .22 * strength), Clear(color, 0));
            c.FillRect(x - radius, y - radius, 2 * radius, 2 * radius);
        });
    }

    private void Desk(Costume wear)
    {
        c.FillStyle = wear switch
        {
            Costume.Space => Lin(0, 214, 0, 270, "#6d7982", "#434d55"),
            Costume.Halloween => Lin(0, 214, 0, 270, "#4b2c3b", "#1f101a"),
            _ => Lin(0, 214, 0, 270, "#613b20", "#3a2110"),
        };
        c.FillRect(0, 214, Card.Table, 56);
        if (wear != Costume.Space)
            for (double i = 0; i < 24; i++)
            {
                var y = 216 + H(i) * 54;
                c.BeginPath();
                c.MoveTo(-5, y);
                c.BezierCurveTo(90, y + 3 * H(i + 1), 200, y - 3 * H(i + 2), Card.Table + 5, y);
                Stroke(i % 2 != 0 ? Rgba(20, 8, 2, .05 + H(i + 9) * .1) : Rgba(235, 175, 115, .05 + H(i + 9) * .1), .9);
            }
        c.FillStyle = "rgba(255,225,180,.3)";
        c.FillRect(0, 214, Card.Table, 1);
    }

    /// <param name="between">Drawn inside: behind the front glass and the front strands.</param>
    private void Bowl(double level, double? plan, double? week, Action between)
    {
        double top = -4 - 58 * level, half = Wide(level);
        Scaled(() =>
        {
            Push(() => { c.Blur = 1.5; Oval(3, 0, 34, 6); Fill("rgba(0,0,0,.55)"); });
            Oval(0, -62, 42, 9);
            Fill("rgba(190,220,235,.13)");
            Inside();
            Fill(Lin(-42, 0, 42, 0, "rgba(210,235,245,.25)", "rgba(200,225,240,.06)", "rgba(200,225,240,.18)"));
            if (level <= .004) return;
            Push(() => { Inside(); c.Clip(); c.BeginPath(); c.Rect(-50, top, 100, 80); c.Clip(); Strands(); });
            Push(() => { Oval(0, top, half, half * .2); c.Clip(); Nest(0, top, half, half * .24, "plain", 26, 5); });
        });
        between();
        Scaled(() =>
        {
            if (level > .004) Push(() =>
            {
                Inside();
                c.Clip();
                c.BeginPath();
                c.MoveTo(-50, top + 2);
                c.QuadraticCurveTo(0, top + 2 + half * .34, 50, top + 2);
                c.LineTo(50, 10);
                c.LineTo(-50, 10);
                c.ClosePath();
                c.Clip();
                Strands();
            });
            Inside();
            Stroke("rgba(225,242,250,.75)", 1.2);
            Oval(0, -62, 42, 9);
            Stroke("rgba(235,248,255,.9)", 1.5);
            Box(-17, -4, 34, 4.5, 2);
            Fill(Lin(-17, 0, 17, 0, "#e4f1f7", "#8fa5b0"));
            c.LineCap = SKStrokeCap.Round;
            c.BeginPath();
            c.MoveTo(-35, -47);
            c.BezierCurveTo(-32, -27, -26, -17, -21, -13);
            Stroke("rgba(255,255,255,.6)", 2.6);
            if (plan is { } even && Rules.BalanceOf(week, even) is { } balance) Even(Wide, v => -4 - 58 * v, level, even / 100, balance.Fits);
        });

        static double Wide(double v) => 15 + 27 * Math.Pow(v, .55);
        void Scaled(Action draw) => Push(() => { c.Translate(BowlX, BowlY); c.Scale(BowlSize, BowlSize); draw(); });

        void Inside()
        {
            c.BeginPath();
            c.MoveTo(-42, -62);
            c.BezierCurveTo(-41, -22, -26, -5, -15, -4);
            c.LineTo(15, -4);
            c.BezierCurveTo(26, -5, 41, -22, 42, -62);
            c.ClosePath();
        }

        void Strands() => Sprite("spaghetti", -48, -70, 96, 74, () =>
        {
            c.FillStyle = "#a3661d";
            c.FillRect(-48, -70, 96, 74);
            for (double i = 0; i < 150; i++)
            {
                double x = -46 + H(i) * 92, y = -68 + H(i + 200) * 70, r = 9 + H(i + 400) * 15, a = H(i + 600) * 6.3;
                Strand(() => c.Ellipse(x, y, r, r * .5, H(i + 800) * 1.2 - .6, a, a + 2 + H(i + 50) * 2.5), "plain", 2.5);
            }
        });
    }

    /// <summary>
    /// The mark of an even use: a line with arrows outside of the glass. Below it the lack is hatched.
    /// Wide and high: half of the width of the vessel and the height for a level; squash: how much the vessel is stretched.
    /// </summary>
    private void Even(Func<double, double> wide, Func<double, double> high, double level, double at, bool fits, double squash = 1)
    {
        double x = wide(at), y = high(at);
        if (!fits) Push(() =>
        {
            c.BeginPath();
            for (double i = 0; i <= 8; i++) { var v = level + (at - level) * i / 8; c.LineTo(wide(v) - 1, high(v)); }
            for (double i = 8; i >= 0; i--) { var v = level + (at - level) * i / 8; c.LineTo(1 - wide(v), high(v)); }
            c.ClosePath();
            Fill("rgba(255,190,80,.22)");
            c.Clip();
            double from = Math.Min(high(level), y), to = Math.Max(high(level), y);
            for (var q = -x - (to - from); q < x; q += 6)
            {
                c.BeginPath();
                c.MoveTo(q, to);
                c.LineTo(q + to - from, from);
                Stroke("rgba(255,196,90,.75)", 1.6);
            }
        });
        c.BeginPath();
        c.MoveTo(-x, y);
        c.LineTo(x, y);
        Stroke("rgba(10,8,6,.85)", 3.6);
        Stroke("#fff3d0", 1.8);
        Pair(k =>
        {
            Poly([[k * (x + .5), y], [k * (x + 6), y - 4 / squash], [k * (x + 6), y + 4 / squash]]);
            Fill(fits ? Good : Amber);
            Stroke("rgba(10,8,6,.85)", .8);
        });
    }

    /// <summary>When the limit ends: the most important words, so they have the whole width.</summary>
    /// <param name="beside">The line of the other half: both are of one size.</param>
    private void Note(Card card, Frame f, double x, double width, double top, string beside = "")
    {
        c.FillStyle = "#0b0a09";
        c.FillRect(x, top, width, Card.Footer);
        var size = Math.Min(23, 23 * (width - 28) / Math.Max(1, Math.Max(c.Measure(card.Note, 23, 700), c.Measure(beside, 23, 700))));
        c.Text(card.Note, x + width / 2, top + 21.5, size, card.Kind switch
        {
            NoteKind.Alarm => Low, NoteKind.Caution => Amber, _ => f.State == State.NoData ? Dim : Good,
        }, .5, 700);
    }

    private void Numbers(Card card, Frame f)
    {
        const double row = 136;
        c.FillStyle = "rgba(255,255,255,.13)";
        c.FillRect(12, row, Words - 12, 1);
        Percent("5 ЧАСОВ", card.Data.Short, card.Short, f.UpsideDown ? row : 4);
        Percent("НЕДЕЛЯ", card.Data.Week, card.Week, f.UpsideDown ? 4 : row);

        void Percent(string name, double? told, double? shown, double y)
        {
            var low = told <= 10;
            Counter(shown, 8, y + 119, low ? Low : "#fff", low ? "#ff3b25" : card.Color, !Works(f) ? .6 : low ? .5 + .5 * Beat(f, 1) : .85);
            c.Text(low ? name + " !" : name, 12, y + 21, 23, low ? Low : Light, 0, 700); // The sign is for those who do not see the difference of colors.
        }
    }

    /// <summary>As at a filling station: whole percents in full height, the tenths on a drum above the sign.</summary>
    private void Counter(double? value, double x, double y, string ink, string light, double strength)
    {
        if (value is not { } number) { c.Text("--", x, y, 128, ink, 0, 700); return; }
        var drum = Rules.DrumOf(number);
        var (whole, size) = ($"{drum.Whole}", drum.Whole > 99 ? 97 : 128);
        var next = x + c.Measure(whole, size, 700) + 1;
        Glow("%", next + 2, y, 42, Shade, 1, 700); // These two stand before the glass.
        if (drum.Whole < 100 && number > 0) Glow($".{drum.Tenth}", next, y - 45, 44, Shade, .8, 700);
        Glow(whole, x, y, size, light, strength, 700);
        if (drum.Whole < 100 && number > 0) Glow($".{drum.Tenth}", next, y - 45, 44, light, strength, 700);
        c.Text(whole, x, y, size, ink, 0, 700);
        if (drum.Whole < 100 && number > 0)
        {
            c.Text(".", next, y - 45, 44, ink, 0, 700);
            Push(() =>
            {
                c.BeginPath();
                c.Rect(next + 10, y - 81, 31, 42);
                c.Clip(); // The old digit goes down, the next one, smaller, comes from above.
                c.Text($"{drum.Tenth}", next + 12.2, y - 45 + drum.Roll * 42, 44, ink, 0, 700);
                if (drum.Roll > 0) c.Text($"{drum.Next}", next + 12.2, y - 87 + drum.Roll * 42, 44, ink, 0, 700);
            });
        }
        c.Text("%", next + 2, y, 42, ink, 0, 700);
    }
}
