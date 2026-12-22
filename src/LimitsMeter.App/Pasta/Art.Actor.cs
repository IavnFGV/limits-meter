using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.App.Pasta;

/// <summary>
/// The eater in action. One cycle for two cameras, the hand is seen in one of them at a time:
/// 0 comes to the bowl, .15-.27 digs, .33 gets sauce, .45 leaves; .38 comes to the eater, .60 bite, .74-.92 goes down, then he chews.
/// </summary>
internal sealed partial class Art
{
    /// <summary>Where the eyes and the mouth are on a mask. Top: where a hat sits.</summary>
    private sealed record Face((double X, double Y, double R)[] Eyes, Dot Mouth, string Lip, string Lid, double Top);

    /// <param name="Poked">The eye that has taken the place of the mouth gets the fork.</param>
    private sealed record Mood(double Open, double Chew, Dot Look, double Lid, double Mess, bool Swapped = false, bool Jumped = false, bool Poked = false);

    private sealed record Look(string[] Cloth, string? Cuff, bool Full, bool Glove = false);

    /// <summary>A tool as it is held now.</summary>
    private readonly record struct Held(double Load, double Angle, bool Finger, double Fill);

    /// <summary>The working end of the tool and how much food is on it.</summary>
    private sealed record Reach(double X, double Y, double Angle, double Load, bool Seen);

    private static readonly string[] Skin = ["#f0c4a2", "#d39d78", "#8f5d42"], Glove = ["#ffffff", "#cfd4d8", "#838b92"];

    private static readonly Dictionary<string, Face> Faces = new()
    {
        ["shaggy"] = new([(-17, -12, 12.5), (15, -14, 10.5)], [1, 17], "#7d3016", "#c4633f", -47),
        ["monitor"] = new([(-19, -13, 12.5), (18, -11, 10.5)], [0, 17], "#2f8a80", "#39454b", -54),
        ["bat"] = new([(-16, -12, 12), (15, -14, 10)], [0, 16], "#24376e", "#5a76c4", -48),
        ["cat"] = new([(-18, -10, 12), (17, -12, 10.5)], [0, 20], "#4a4f57", "#7d848e", -44),
        ["frog"] = new([(-25, -42, 14), (24, -44, 12)], [0, 12], "#2c6424", "#5fa845", -50),
        ["panda"] = new([(-19, -9, 10.5), (18, -11, 9.5)], [0, 21], "#55524c", "#1d1d20", -46),
        ["pig"] = new([(-20, -17, 10.5), (19, -19, 9.5)], [0, 27], "#b0566a", "#e08a9b", -46),
        ["chicken"] = new([(-18, -14, 12.5), (17, -16, 11)], [0, 15], "#e8952b", "#d9d2c2", -48),
        ["alien"] = new([(-21, -14, 16), (20, -16, 14.5)], [0, 25], "#3c7a4c", "#6cc27f", -58),
        ["robot"] = new([(-18, -14, 13), (18, -14, 11)], [0, 18], "#3d474d", "#7b8a92", -46),
        ["skull"] = new([(-18, -10, 9.5), (17, -12, 8.5)], [0, 27], "#8a7c62", "#2a241c", -50),
        ["pumpkin"] = new([(-20, -11, 12), (18, -13, 10.5)], [0, 19], "#8a3a08", "#d9741c", -42),
        ["cactus"] = new([(-14, -14, 11.5), (14, -16, 10)], [0, 16], "#1f5a34", "#4c9a5c", -58),
        ["octopus"] = new([(-18, -8, 13), (17, -10, 11.5)], [0, 19], "#6d2a6b", "#a854a0", -60),
        ["granny"] = new([(-17, -8, 11), (16, -9, 9.5)], [0, 20], "#b2344a", "#d9a583", -50),
    };

    private static readonly Dictionary<Costume, Look> Looks = new()
    {
        [Costume.None] = new(["#8fa9b8", "#5d7787", "#33454f"], null, false),
        [Costume.Santa] = new(["#e2463a", "#b01d1d", "#620c12"], "#f7f4ee", true),
        [Costume.Halloween] = new(["#4d4358", "#2a2333", "#120e18"], "#e07a1f", true),
        [Costume.Chef] = new(["#ffffff", "#dfe1e3", "#9da3a8"], "#c9ced2", true),
        [Costume.Space] = new(["#fafafa", "#cfd4d8", "#848c93"], "#e8702a", true, Glove: true),
        [Costume.Birthday] = new(["#f0c65a", "#cc9730", "#7a5514"], null, false),
    };

    private static Face FaceOf(string eater) => Faces[eater];
    private static Look LookOf(Costume wear) => Looks[wear];

    private Action? Draft(string eater) => eater switch
    {
        "cat" => Cat, "frog" => Frog, "panda" => Panda, "pig" => Pig, "chicken" => Chicken, "alien" => Alien, "robot" => Robot,
        "skull" => Skull, "pumpkin" => Pumpkin, "cactus" => Cactus, "octopus" => Octopus, "granny" => Granny, _ => null,
    };

    private Ink Metal(double w) => Lin(-w, 0, w, 0, "#f7fafc", "#b9c3cb", "#6d7881");
    private Ink Wood(double w) => Lin(-w, 0, w, 0, "#e3b070", "#b27a3e", "#6b4119");

    private void Strand(Action draw, string kind = "plain", double width = 2.6)
    {
        var (dark, middle, light) = kind switch
        {
            "wet" => ("#7d3410", "#e39a35", "#ffd98a"), "dry" => ("#7c6a3c", "#d2bd80", "#f3e7bd"), _ => ("#8a5a14", "#eebc4c", "#fff0b8"),
        };
        (c.LineCap, c.LineJoin) = (SKStrokeCap.Round, SKStrokeJoin.Round);
        c.BeginPath();
        draw();
        Stroke(dark, width + 1.1);
        Stroke(middle, width);
        Push(() => { c.Translate(-width * .16, -width * .2); c.Alpha *= .75; Stroke(light, width * .28); });
    }

    /// <summary>A lock of fur from the centre outwards.</summary>
    private void Tuft(double a, double r0, double r1, double w, double bend, string[] tones)
    {
        var (cs, sn, m) = (Math.Cos(a), Math.Sin(a), (r0 + r1) / 2);
        var tip = new Dot(Math.Cos(a + bend) * r1, Math.Sin(a + bend) * r1);
        var (nx, ny) = (-sn * w, cs * w);
        c.BeginPath();
        c.MoveTo(cs * r0 + nx, sn * r0 + ny);
        c.QuadraticCurveTo(cs * m + nx * 1.1, sn * m + ny * 1.1, tip.X, tip.Y);
        c.QuadraticCurveTo(cs * m - nx * .9, sn * m - ny * .9, cs * r0 - nx, sn * r0 - ny);
        c.ClosePath();
        Fill(Lin(cs * r0, sn * r0, tip.X, tip.Y, tones));
        Stroke("rgba(60,18,5,.25)", .5);
        c.BeginPath();
        c.MoveTo(cs * r0, sn * r0);
        c.QuadraticCurveTo(cs * m + nx * .3, sn * m + ny * .3, Lerp(cs * m, tip.X, .8), Lerp(sn * m, tip.Y, .8));
        Stroke("rgba(255,225,200,.22)", .7);
    }

    private void Mask(string eater, Mood mood)
    {
        var face = FaceOf(eater);
        HeadBase(eater);
        var (first, second) = (face.Eyes[0], face.Eyes[1]);
        var (mouth, size) = (face.Mouth, 1.0);
        if (mood.Swapped) (first, second) = ((first.X, first.Y + 5, 8), (second.X, second.Y - 2, 15));
        if (mood.Jumped) // The mouth in the place of an eye, the eye in the place of the mouth.
        {
            (mouth, size) = (new(second.X - 1, second.Y + 1), .8);
            second = (face.Mouth.X, face.Mouth.Y - 1, 14.5);
        }
        Eye(first.X, first.Y, first.R, mood.Look, mood.Lid, face.Lid);
        Eye(second.X, second.Y, second.R, mood.Look, mood is { Jumped: true, Poked: true } ? 1 : mood.Lid, face.Lid);
        Push(() => { c.Translate(mouth.X, mouth.Y); c.Scale(size, size); Mouth(0, 0, mood.Open, face.Lip, mood.Mess, mood.Chew); });
    }

    /// <summary>An elbow or a knee between two ends of given lengths.</summary>
    private static Dot ElbowOf(Dot s, Dot h, double l1, double l2, double bend)
    {
        var (dx, dy) = (h.X - s.X, h.Y - s.Y);
        var d = Clamp(Hypot(dx, dy), Math.Abs(l1 - l2) + 1, l1 + l2 - 1);
        var (a, k) = (Math.Atan2(dy, dx), Math.Acos(Clamp((l1 * l1 + d * d - l2 * l2) / (2 * l1 * d), -1, 1)));
        return new(s.X + Math.Cos(a + k * bend) * l1, s.Y + Math.Sin(a + k * bend) * l1);
    }

    /// <returns>Direction of the forearm.</returns>
    private Dot Arm(Dot s, Dot h, double bend, Costume wear, double l1 = 50, double l2 = 50)
    {
        var look = LookOf(wear);
        var e = ElbowOf(s, h, l1, l2, bend);
        var d = Hypot(h.X - e.X, h.Y - e.Y);
        var u = new Dot((h.X - e.X) / d, (h.Y - e.Y) / d);
        var wrist = new Dot(h.X - u.X * 7, h.Y - u.Y * 7);
        var cuff = look.Full ? new Dot(h.X - u.X * 15, h.Y - u.Y * 15) : new Dot(Lerp(e.X, h.X, .3), Lerp(e.Y, h.Y, .3));
        Limb(cuff, wrist, look.Full ? 6 : 8, 5.2, look.Glove ? look.Cloth : Skin);
        Limb(s, e, 15, 11.5, look.Cloth);
        Folds(s, e, 11);
        Limb(e, cuff, 11.5, look.Full ? 8.5 : 10, look.Cloth);
        if (look.Full) Folds(e, cuff, 8, 2);
        var w = look.Full ? 10 : 11; // A cuff or a rolled sleeve.
        Limb(new(cuff.X - u.X * 4, cuff.Y - u.Y * 4), cuff, w, w, look.Cuff is { } color ? [color, color, "#6b6560"] : look.Cloth);
        return u;
    }

    private void Leg(Reach m, Dot hip, double bend)
    {
        var (cs, sn) = (Math.Cos(m.Angle), Math.Sin(m.Angle));
        var ankle = new Dot(m.X + 20 * cs - 40 * sn, m.Y + 20 * sn + 40 * cs);
        var knee = ElbowOf(hip, ankle, 78, 74, bend);
        string[] cloth = ["#5b6b86", "#36425a", "#171d2a"];
        Limb(hip, knee, 21, 16, cloth);
        Limb(knee, ankle, 16, 10, cloth);
        Folds(knee, ankle, 12);
        Folds(hip, knee, 15);
        At(m.X, m.Y, m.Angle, () =>
        {
            Limb([19, 34], [16, 44], 8, 8, ["#fffaf0", "#dcd5c6", "#958d7d"]);
            c.BeginPath();
            c.MoveTo(3, -6);
            c.BezierCurveTo(14, -10, 17, 2, 18, 14);
            c.LineTo(28, 30);
            c.QuadraticCurveTo(29, 40, 24, 46);
            c.LineTo(4, 50);
            c.ClosePath();
            Fill(Lin(2, 0, 28, 20, "#f0574a", "#b8231f", "#620d10"));
            Stroke("#3f0709", .8);
            Box(-3, -8, 8, 60, 4);
            Fill(Lin(-3, 0, 5, 0, "#ffffff", "#c9c2b4"));
            Stroke("#6b6558", .6);
            c.FillStyle = "#8b8475";
            for (double i = 0; i < 11; i++) c.FillRect(-3.6, -4 + i * 5, 2.2, 2.4);
            c.LineCap = SKStrokeCap.Round;
            for (double i = 0; i < 4; i++) { c.BeginPath(); c.MoveTo(12 + i * 2, 8 + i * 5.5); c.LineTo(20 + i * 2, 5 + i * 5.5); Stroke("#fff", 1.7); }
        });
    }

    /// <summary>Angles of the tool: down and at the mouth.</summary>
    private static (double Low, double High) HoldOf(Tool tool) => tool switch
    {
        Tool.Foot => (-.45, -.12), Tool.Ladle => (-.7, -1.05), Tool.Bottle => (-1.3, -2.5), Tool.Hands => (-.6, -1.1), Tool.Racket => (-.4, -.75), _ => (-.45, -.98),
    };

    /// <summary>From the working end to the hand. Food: a lump lies on this tool.</summary>
    private static (double Grip, bool Food) GripOf(Tool tool) => tool switch
    {
        Tool.Fork => (50, true), Tool.Chopsticks => (52, true), Tool.Ladle => (60, false), Tool.Wrench => (56, true), Tool.Pitchfork => (74, true),
        Tool.Plunger => (62, true), Tool.Racket => (84, true), Tool.Rake => (78, true), Tool.Bottle => (34, false), Tool.CandyCane => (56, true),
        Tool.Broom => (84, true), _ => (20, true),
    };

    private void Draw(Tool tool, Held held)
    {
        switch (tool)
        {
            case Tool.Fork: Fork(held); break;
            case Tool.Chopsticks: Chopsticks(held); break;
            case Tool.Ladle: Ladle(held); break;
            case Tool.Wrench: Wrench(held); break;
            case Tool.Pitchfork: Pitchfork(held); break;
            case Tool.Plunger: Plunger(held); break;
            case Tool.Racket: Racket(held); break;
            case Tool.Rake: Rake(held); break;
            case Tool.Bottle: KetchupBottle(0, 0, held.Fill, true); break;
            case Tool.CandyCane: CandyCane(held); break;
            case Tool.Broom: Broom(held); break;
        }
    }

    /// <summary>The right camera. It is drawn in a mirror, so the hand comes from the left, from the bowl.</summary>
    private static Reach ToMouth(double u, Tool tool, Dot mouth)
    {
        var k = Span(u, .4, .58) * (1 - Span(u, .73, .93));
        var hit = u is > .57 and < .72 ? Math.Sin((u - .57) / .15 * Math.PI) * 5 : 0;
        var (low, high) = HoldOf(tool);
        return new(Lerp(222, mouth.X + 9 - hit, k) + Math.Sin(k * Math.PI) * 14, Lerp(312, mouth.Y + 1, k), Lerp(low, high, k), u < .63 ? 1 : 0, u is > .4 and < .93);
    }

    /// <summary>The hand at the bowl. Above the rim the handle is almost flat, to keep away from the numbers.</summary>
    private static Reach ToBowl(double u, Tool tool, double x, double rim, double top)
    {
        var (k, dip) = (Span(u, 0, .1) * (1 - Span(u, .38, .46)), Span(u, .08, .16) * (1 - Span(u, .25, .33)));
        var dig = u is > .15 and < .27 ? Math.Sin((u - .15) / .12 * Math.PI * 3) * 6 : 0;
        var deep = tool == Tool.Ladle ? rim + 6 : Math.Max(top + 9, rim);
        var (flat, down) = tool switch { Tool.Foot => (-1.5, -1.15), Tool.Ladle => (-1.72, -2.0), _ => (-1.72, -2.55) };
        return new(Lerp(x + 170, x + dig, k), Lerp(rim - 9, deep, dip), Lerp(flat, down, dip) + dig * .02,
            u < .17 ? 0 : Clamp((u - .17) / .08), u < .46 && tool != Tool.Bottle);
    }

    /// <summary>Never more on the fork than is left.</summary>
    private static Reach Some(Reach m, Tool tool, double pasta) =>
        tool == Tool.Ladle ? m : m with { Load = m.Load * (pasta < .01 ? 0 : Clamp(.35 + pasta * 1.3)) };

    private static string KindOf(double sauce) => sauce > .3 ? "wet" : sauce > .02 ? "plain" : "dry";

    /// <summary>The hand with a tool at the bowl. The sauce is on the food only after the bottle has poured it.</summary>
    private void Scoop(Frame f, double x, double rim, double top)
    {
        var (u, tool) = (f.Part, f.Tool);
        var m = Some(ToBowl(u, tool, x, rim, top), tool, f.Pasta);
        if (!m.Seen) return;
        var wet = u > .33;
        if (tool == Tool.Ladle) m = m with { Load = wet ? m.Load * Clamp(.4 + f.Sauce) : 0 };
        if (tool != Tool.Ladle && f.Pasta > .1 && m.Load > .5 && u is > .26 and < .36)
            for (double i = 0; i < 4; i++) // Drawn up after the tool.
                Strand(() => { c.MoveTo(x - 16 + i * 9, top + 3); c.QuadraticCurveTo(Lerp(x, m.X, .5), top + 6, m.X - 4 + i * 2, m.Y + 5); }, "plain", 2.2);
        var light = m.Load * Clamp((u - .15) * 12) * Clamp((.46 - u) * 12);
        Shine(m.X, m.Y + 10, 52, wet && f.Sauce > .02 ? "#ff7a35" : "#ffd257", light);
        Hold(m, new(m.X + 124, m.Y + 16), new(m.X + 150, m.Y + 60), f, wet ? f.Sauce : 0, f.Sauce > .02 && !wet ? "plain" : null, -1);
    }

    private void Food(Reach m, string kind, double sauce, double t, bool big = false)
    {
        if (m.Load <= .02) return;
        var k = m.Load * (big ? 1.45 : 1);
        Hanging(m.X, m.Y + 3, Math.Round(5 * k), 30 * k, kind, t, 4);
        Nest(m.X, m.Y, 13 * k, 10 * k, kind, 11, 8);
        if (sauce > .02) SauceBlob(m.X - 1, m.Y - 5 * k, 7 * k, 3.6 * k, 2);
        if (sauce > .3) Drop(m.X + 4, m.Y + 26 * k + t * 30 % 14, 1.7);
    }

    /// <summary>A hand or a leg with a tool and food. The same for both cameras, so they cannot differ.</summary>
    private void Hold(Reach m, Dot shoulder, Dot hip, Frame f, double sauce, string? kind, double bend = 1)
    {
        var (tool, wear, t) = (f.Tool, f.Costume, f.Time);
        var (glove, extra) = (LookOf(wear).Glove, f.Has(Glitch.Finger));
        kind ??= KindOf(sauce);
        if (tool == Tool.Foot)
        {
            Leg(m, hip, bend);
            Push(() => { c.Translate(m.X - 4, m.Y + 4); c.Scale(.72, .72); Food(m with { X = 0, Y = 0 }, kind, sauce, t); });
            return;
        }
        var (grip, food) = GripOf(tool);
        var (cs, sn) = (Math.Cos(m.Angle), Math.Sin(m.Angle));
        var shake = tool == Tool.Bottle ? Math.Sin(t * 26) * 3 : 0;
        var h = new Dot(m.X - sn * grip, m.Y + cs * grip + shake);
        var direction = Arm(shoulder, h, bend, wear);
        var side = direction.X * cs + direction.Y * sn < 0 ? 1 : -1;
        if (tool == Tool.Hands)
        {
            var a = Math.Atan2(m.Y - h.Y, m.X - h.X) + Math.PI / 2;
            At(h.X, h.Y, a, () => { c.Scale(1.25, 1.25); OpenHand(1, glove, extra); });
            Food(m, kind, sauce, t);
            At(h.X, h.Y, a, () =>
            {
                double[] fingers = extra ? [-11, -5.6, -.2, 5.2] : [-9, -3, 3];
                foreach (var x in fingers)
                {
                    Box(x, -21 - Math.Abs(x) * .1, 5.2, 18, 2.6);
                    Fill(glove ? "#dfe3e6" : Lin(x, 0, x + 5, 0, Skin));
                    Stroke("rgba(60,25,12,.5)", .6);
                }
            });
            return;
        }
        At(h.X, h.Y, m.Angle, () => Fist(side, false, glove, false));
        At(m.X, m.Y + shake, m.Angle, () => Draw(tool, new(m.Load, m.Angle, extra, sauce < .02 ? 0 : sauce)));
        At(h.X, h.Y, m.Angle, () => Fist(side, true, glove, extra));
        if (food) Food(m, kind, sauce, t, tool is Tool.Pitchfork or Tool.Racket or Tool.Rake or Tool.Broom);
        if (tool == Tool.Bottle && sauce > .02) Drop(m.X - 2, m.Y + 6 + t * 44 % 24, 2.1);
    }

    /// <summary>The right camera: the eater down to the waist, without a table.</summary>
    private void Actor(Frame f)
    {
        const double headX = 154, headY = 104;
        var (eater, wear, pose, u, t, sauce, pasta, tool) = (f.Eater, f.Costume, f.Pose, f.Part, f.Time, f.Sauce, f.Pasta, f.Tool);
        var guise = f.Guise;
        var (masked, right2) = (guise is { On: >= 1 }, guise is { Right: true });
        var (glove, face, eats) = (LookOf(wear).Glove, FaceOf(masked ? guise!.Mask : eater), pose is Pose.Eats or Pose.Frozen);
        var y = headY + Math.Sin(t * 1.7) * .8 + (eats ? Math.Sin(u * Tau) * 1.6 : pose == Pose.Idle ? 3 : pose == Pose.Waits ? 6 : 0);
        double blink = (t + .4) % 3.7 < .14 ? 1 : 0;
        var kind = KindOf(sauce);
        var m = Some(ToMouth(u, tool, new(right2 ? headX + face.Mouth.X : headX - face.Mouth.X, y + face.Mouth.Y)), tool, pasta);
        var jump = f.Has(Glitch.Mouth) && u > .5; // It runs away right before the bite.
        Dot left = [103, 194], right = [205, 194];
        Torso(wear);
        if (pose != Pose.Cheers)
        {
            var busy = eats && m.Seen;
            if (pose != Pose.Unmasks && guise is not { On: > 0 and < 1 } && !(busy && right2)) Hang(right, 1);
            if (!busy || right2) Hang(left, -1);
        }
        // While the hand is at the bowl he looks there: down and to its side.
        Dot gaze = m.Seen ? new(Clamp((headX - m.X) / 40, -1, 1), Clamp((m.Y - y) / 60, -1, 1)) : u < .5 ? new(-1, .8) : new(0, .2);
        if (right2) gaze = gaze with { X = -gaze.X };
        var open = Span(u, .42, .56) * (1 - Span(u, .64, .7));
        var chew = u > .7 ? Math.Abs(Math.Sin((u - .7) * 26)) * (1 - Span(u, .9, 1)) : 0;
        var mood = pose switch
        {
            Pose.Idle => new Mood(0, 0, new(Math.Sin(t * .35) * .5, .25), blink > 0 ? 1 : .42, .4),
            Pose.Waits => new Mood(.06, 0, new(-.9, .9), blink > 0 ? 1 : .3, .2),
            Pose.Cheers => new Mood(.8 + .2 * Math.Sin(t * 9), 0, new(0, -.8), 0, .4),
            Pose.Unmasks => new Mood(.1, 0, new(1, -.3), .1, 0),
            _ => new Mood(open, chew, gaze, Math.Max(blink, .08), sauce > .02 ? .9 : 0, f.Has(Glitch.Eyes), jump, u is > .57 and < .74),
        };
        if (pose == Pose.Unmasks)
        {
            Head(headX, y, 0, mood); // Under the mask there is the same one: nobody's face is ever seen.
            var k = Ease((u - .15) / .5);
            var (maskX, maskY) = (Lerp(headX, 200, k), Lerp(y, 62, k) - Math.Sin(k * Math.PI) * 26);
            if (k <= .02) { Hang(right, 1); return; }
            At(maskX, maskY, k * .5, () => { c.Scale(.86, .86); Mask(eater, new(0, 0, new(0, 0), .2, .3)); HatFront(wear, eater, t); });
            Arm(right, new(maskX + 12, maskY + 50), 1, wear, 54, 54);
            At(maskX + 12, maskY + 50, 0, () => Fist(1, true, glove, false));
            return;
        }
        if (pose == Pose.Cheers)
        {
            Head(headX, y, Math.Sin(t * 6) * .05, mood);
            Pair(q =>
            {
                var h = new Dot(154 + q * (72 + Math.Sin(t * 7 + q) * 4), 96 + Math.Cos(t * 7) * 4);
                Arm(q < 0 ? left : right, h, q, wear, 52, 58);
                At(h.X, h.Y, q * .15, () => OpenHand(q, glove, false));
            });
            return;
        }
        Head(headX, y, pose switch { Pose.Idle => .05, Pose.Waits => Math.Sin(t * .8) * .03 - .04, _ => Math.Sin(u * Tau) * .035 }, mood);
        if (guise is { On: > 0 and < 1 }) // The hand brings the mask from its peg, or takes it back.
        {
            var (k, peg, sits) = (Ease(guise.On), PegOf(guise.Worn), guise.Turn >= 1);
            if (sits) peg = new(peg.X, FilmHeight - 8 - peg.Y); // The peg stays where it is, only he has turned over.
            var (atX, atY) = (Lerp(peg.X, headX, k), Lerp(peg.Y, y, k) + Math.Sin(k * Math.PI) * 22);
            Arm(right, new(atX + 34, atY + 30), 1, wear, 66, 62);
            At(atX, atY, sits ? (1 - k) * Math.PI : Math.Sin(k * Math.PI) * .35, () => { var size = Lerp(PegSize, 1, k); c.Scale(size, size); Mask(guise.Mask, new(.1, 0, new(0, .2), .1, .3)); });
            At(atX + 34, atY + 30, .3, () => Fist(1, true, glove, false));
        }
        if (!eats) return;
        if (f.Has(Glitch.Through) && pasta > .01) Hanging(headX - 26, y - 40, 4, 34, kind, t, 9);
        var lips = jump ? new Dot(face.Eyes[1].X - 1, face.Eyes[1].Y + 1) : face.Mouth;
        if (u is > .62 and < .92 && pasta > .01 && tool is not (Tool.Ladle or Tool.Bottle))
            Hanging(headX + lips.X, y + lips.Y + 3, 4, 34 * (1 - (u - .62) / .3), kind, t, 2);
        if (m.Seen) Push(() =>
        {
            if (!right2) { c.Translate(2 * headX, 0); c.Scale(-1, 1); }
            Hold(m, right, new(236, 304), f, sauce, null);
        });
        if (tool == Tool.Ladle && u is > .5 and < .74)
            for (double i = 0; i < 4; i++) Drop((right2 ? m.X : 2 * headX - m.X) - 8 + i * 5, m.Y + 14 + (t * 40 + i * 9) % 30, 1.8);

        void Hang(Dot shoulder, double q) => Arm(shoulder, new(shoulder.X + q * 20, 330), -q, wear, 74, 70);
        void Head(double x, double top, double angle, Mood now) => At(x, top, angle, () =>
        {
            if (!masked) { Mask(eater, now); HatFront(wear, eater, t); return; }
            Push(() => { c.Scale(1.08, 1.08); Mask(eater, new(0, 0, new(0, 0), 1, 0)); }); // His own ears stick out from behind.
            Mask(guise!.Mask, now);
            HatFront(wear, guise.Mask, t);
        });

    }

    /// <summary>The masks that are not needed now. They hang head down, as their owner does.</summary>
    private void Pegs(Guise all)
    {
        foreach (var second in new[] { false, true })
        {
            if (all.On > 0 && all.Worn == second) continue;
            var peg = PegOf(second);
            Box(peg.X - 2.5, peg.Y - 34, 5, 12, 2);
            Fill("#8a6a45");
            At(peg.X, peg.Y, 0, () => { c.Scale(PegSize, PegSize); Mask(second ? all.Second : all.First, new(0, 0, new(0, .4), .62, 0)); });
        }
    }

    /// <summary>Where the masks hang while he does not need them: on the side of the second bowl.</summary>
    private static Dot PegOf(bool second) => new(231, second ? 104 : 44);
    private const double PegSize = .44;

    private void SetPiece(Frame f)
    {
        var (wear, t) = (f.Costume, f.Time);
        Room(wear);
        if (wear == Costume.Santa) { SnowOn(t); Garland(t); }
        if (f.Pose == Pose.Gone) // An empty chair with the mask on its back.
        {
            Box(92, 150, 124, 150, 14);
            Fill(Lin(92, 0, 216, 0, "#7d5030", "#4a2a17"));
            Stroke("#24130a", 1);
            for (double i = 0; i < 4; i++) { Box(106 + i * 26, 168, 16, 130, 5); Fill("#1c110a"); }
            Push(() => { c.Blur = 2; Oval(160, 160, 58, 50); Fill("rgba(0,0,0,.5)"); });
            At(150, 142, -.14 + Math.Sin(t * .6) * .012, () => { Mask(f.Eater, new(0, 0, new(0, .8), .72, 0)); HatFront(wear, f.Eater, t); });
            return;
        }
        if (f.Guise is { } masks) Push(() => { Hang(); Pegs(masks); });
        Push(() =>
        {
            if (f.Guise is { Turn: > 0 and < 1 } guise) // Head over heels.
            {
                const double middle = (FilmHeight - 8) / 2;
                c.Translate(154, middle);
                c.Rotate(Math.PI * (1 - Ease(guise.Turn)));
                c.Scale(.88, .88);
                c.Translate(-154, -middle);
            }
            else if (f.UpsideDown) Hang(); // The hand still comes from the side of the bowl.
            Actor(f);
            if (f.Event == Happening.RefillWeek) RainOf(f.Part, FilmWidth, FilmHeight, 46);
        });

        void Hang() { c.Translate(0, FilmHeight - 8); c.Scale(1, -1); }
    }
}
