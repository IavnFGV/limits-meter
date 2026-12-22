using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using LimitsMeter.Core;

namespace LimitsMeter.App;

/// <summary>One card on the screen: ready pictures in layers. A frame only changes their transforms and opacity.</summary>
internal sealed class CardView : ContainerVisual
{
    private static readonly Typeface Bold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
        Heavy = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal); // The names, as in the other scene.
    private static readonly Brush Cream = Palette.Solid(255, 248, 232), Plain = Palette.Solid(255, 244, 219), Red = Palette.Solid(255, 111, 113),
        Idle = Palette.Solid(171, 185, 183), Warning = Palette.Solid(255, 140, 130), Calm = Palette.Solid(205, 196, 172), Amber = Palette.Solid(255, 196, 92),
        Plate = Palette.Solid(92, 14, 20, 235), LampRed = Palette.Solid(226, 44, 48), LampAmber = Palette.Solid(236, 160, 44), Matte = Palette.Solid(104, 112, 118, 120), Halo = Palette.Solid(6, 14, 20, 120);
    // The numbers stand over moving water: tinted glass and a thick outline keep them apart from it.
    private static readonly Brush Tint = Palette.Solid(6, 14, 20, 110);
    private static readonly Pen Outline = Frozen(new Pen(Palette.Solid(6, 14, 20, 225), 3.4) { LineJoin = PenLineJoin.Round }),
        ThinOutline = Frozen(new Pen(Palette.Solid(6, 14, 20, 225), 2.4) { LineJoin = PenLineJoin.Round });
    private readonly double dpi;
    private readonly Geometry logo;
    private readonly Color accent;
    private readonly Brush shine;
    private readonly DrawingVisual nameLight = new(); // Soft light behind the words; made again only with them.
    private readonly DrawingVisual[] numberLights;
    private readonly Engine[] engines;
    private readonly Part wheel;
    private readonly DrawingVisual words = new();
    private readonly Rect frame;
    private CardText? beside;
    private CardText? text;

    /// <summary>Two engines and one wheel between them.</summary>
    public bool Double { get; }

    public CardView(CardArt art, Geometry logo, double dpi)
    {
        (this.logo, this.dpi, accent, frame, Double) = (logo, dpi, art.Accent, art.Name, art.Twin);
        shine = Palette.Solid(Palette.Mix(accent, Colors.White, .8));
        engines = [.. (art.Twin ? new[] { false, true } : [false]).Select(mirrored => new Engine(art, mirrored))];
        foreach (var engine in engines) Children.Add(engine.Below);
        var card = new DrawingVisual();
        using (var canvas = card.RenderOpen()) canvas.DrawImage(art.Card, new Rect(0, 0, art.Full, CardArt.Height));
        Children.Add(card);
        foreach (var engine in engines) Children.Add(engine.Over);
        wheel = Add(this, art.Wheel);
        var rim = Add(this, art.Rim);
        rim.Place(1, 0, 0, 1, Machine.WheelX, Machine.WheelY);
        wheel.Show(1);
        rim.Show(1);
        foreach (var engine in engines) Children.Add(engine.Rods);
        Children.Add(nameLight);
        numberLights = [.. engines.Select(_ => new DrawingVisual { Opacity = .5 })]; // The level of the water must stay seen.
        foreach (var light in numberLights) Children.Add(light);
        Children.Add(words);
    }

    private static Part Add(ContainerVisual parent, CardArt.Sprite sprite)
    {
        var part = new Part(sprite);
        parent.Children.Add(part);
        return part;
    }

    private static Part[] Many(int count, ContainerVisual parent, CardArt.Sprite sprite) =>
        [.. Enumerable.Range(0, count).Select(_ => Add(parent, sprite))];

    /// <summary>The wheel and everything fixed to it.</summary>
    /// <param name="twin">Null when the card has only one engine.</param>
    public void Turn(Machine machine, Twin? twin = null)
    {
        var (cos, sin) = (Math.Cos(machine.Angle), Math.Sin(machine.Angle));
        wheel.Place(cos, sin, -sin, cos, Machine.WheelX, Machine.WheelY);
        for (var i = 0; i < engines.Length; i++) engines[i].Turn(machine.Angle, twin?.Held(i == 1) ?? 1);
        // The name breathes while the service works, as in the other scene. In steps: every change draws this corner again.
        Fade(nameLight, machine.Rpm > 0 ? Math.Round((.8 - .2 * Math.Cos(machine.Phase * Math.PI)) * 20) / 20 : .5);
    }

    /// <summary>Water, fire and steam of one engine.</summary>
    public void Flow(bool other, Machine machine, Machine turning, double held, ServiceLimits limits, double ratio, long now) =>
        // The second piston moves the other way: it squeezes half a turn later.
        engines[other ? 1 : 0].Flow(machine, turning.Angle + (other ? Math.PI : 0), held, limits, ratio, now);

    private static void Fade(ContainerVisual visual, double opacity)
    {
        if (visual.Opacity != opacity) visual.Opacity = opacity;
    }

    /// <param name="second">The numbers of the second engine.</param>
    public void Write(CardText value, CardText? second = null)
    {
        if (value == text && second == beside) return;
        Dispatcher.VerifyAccess(); // Before anything is remembered as drawn.
        (text, beside) = (value, second);
        using var canvas = words.RenderOpen();
        const double sign = 19, gap = 5;
        var middle = frame.Y + frame.Height / 2;
        var name = Format(value.Title, 17, shine, Heavy);
        var size = Math.Min(17, 17 * (frame.Width - sign - gap - 16) / name.Width);
        name = Format(value.Title, size, shine, Heavy);
        var start = frame.X + (frame.Width - sign - gap - name.Width) / 2;
        var nameAt = new Point(start + sign + gap, middle - name.Height / 2 - 1);
        var mark = new MatrixTransform(sign / Logos.Side, 0, 0, sign / Logos.Side, start, middle - sign / 2);
        canvas.DrawRoundedRectangle(null, new Pen(shine, 1.6), frame, 9, 9);
        canvas.PushTransform(mark);
        canvas.DrawGeometry(shine, null, logo);
        canvas.Pop();
        canvas.DrawText(name, nameAt);
        Shine(nameLight, new Rect(frame.X - 9, 0, frame.Width + 17, 46), 7, light =>
        {
            var brush = Palette.Solid(accent);
            light.DrawRoundedRectangle(null, new Pen(brush, 5), frame, 9, 9);
            light.PushTransform(mark);
            light.DrawGeometry(brush, new Pen(brush, 3), logo);
            light.Pop();
            light.DrawGeometry(brush, new Pen(brush, 2.5), name.BuildGeometry(nameAt));
        });
        Numbers(value, false);
        if (second != null) Numbers(second, true);

        // The places are those of the left engine; Side finds the same place in the mirror.
        void Numbers(CardText value, bool other)
        {
            var week = Number(value, value.Weekly, value.Weekly.Length > 3 ? 23 : 28, Side(74), 35, value.WeeklyLow);
            var hours = Number(value, value.Short, 22, Side(73), 124, value.ShortLow, value.ShortIdle);
            Shine(numberLights[other ? 1 : 0], new Rect(Side(72) - 68, 4, 136, 160), 9, light =>
            {
                foreach (var (shape, low) in new[] { (week, value.WeeklyLow), (hours, value.ShortLow) })
                    light.DrawGeometry(null, new Pen(low ? LampRed : Palette.Solid(accent), 9) { LineJoin = PenLineJoin.Round }, shape);
            });
            Text("НЕДЕЛЯ", 11, Side(74), 60, Plain, outline: ThinOutline);
            Text("5 ЧАСОВ", 10, Side(73), 143, Plain, outline: ThinOutline);
            if (Double)
            {
                var wait = value.WeeklyLeft == "" ? value.WeeklyReset : value.WeeklyLeft; // The day is told by the hint.
                Text(wait, Math.Min(13.5, 13.5 * 63 / Math.Max(1, Format(wait, 13.5, Plain).Width)), Side(202), 53.5, Plain);
                Text(other ? LimitModel.OtherGroup : LimitModel.OwnGroup, 11.5, Side(188), 79, shine, face: Heavy);
            }
            else if (value.WeeklyLeft == "") Text(value.WeeklyReset, 14, 222, 53.5, Plain);
            else
            {
                Text(value.WeeklyLeft, value.WeeklyLeft.Length > 6 ? 10.5 : 12.5, 171, value.WeeklyLeft.Length > 6 ? 45.6 : 43.6, Plain, left: true);
                Text(value.WeeklyReset, value.WeeklyLeft.Length > 6 ? 8 : 9, 278, 54.2, Calm, right: true);
            }
            Text(value.ShortReset, value.ShortReset.Length > 7 ? 12 : 14, Side(CardArt.Inlet + 49), 90.5, Plain);
            // The line below is not mirrored: each half has its own.
            var (begin, lamp, room) = !Double ? (0.0, 15.5, 254.0) : (other ? CardArt.Wide / 2 : 0, 11.5, 218.0);
            if (value.Kind == NoteKind.Alarm) canvas.DrawRoundedRectangle(Plate, null, new Rect(begin + 5, 171, Double ? 235 : 280, 14.5), 6, 6);
            if (value.Kind != NoteKind.None) Lamp(begin + lamp, value.Kind == NoteKind.Alarm);
            var wide = Math.Max(Format(value.Note, 12, Calm).Width, Format(second?.Note ?? "", 12, Calm).Width); // Both halves in one size.
            if (other) wide = Math.Max(wide, Format(text!.Note, 12, Calm).Width);
            var points = Math.Min(12, 12 * room / Math.Max(1, wide));
            Text(value.Note, points, begin + lamp + 9.5, 167 + (12 - points) * .8, value.Kind switch { NoteKind.Alarm => Warning, NoteKind.Caution => Amber, _ => Calm }, left: true);

            double Side(double x) => other ? CardArt.Wide - x : x;
        }

        // The sign and the plate tell an alarm also to those who do not see the difference of colors.
        void Lamp(double x, bool alarm)
        {
            canvas.DrawEllipse(Palette.Brass, null, new Point(x, 178.2), 5.6, 5.6);
            canvas.DrawEllipse(alarm ? LampRed : LampAmber, null, new Point(x, 178.2), 4.4, 4.4);
            if (!alarm) return;
            canvas.DrawRoundedRectangle(Cream, null, new Rect(x - .7, 175.2, 1.4, 3.7), .7, .7);
            canvas.DrawEllipse(Cream, null, new Point(x, 180.6), .8, .8);
        }

        Geometry Number(CardText value, string number, double points, double x, double y, bool low, bool idle = false)
        {
            var main = Format(number, points, value.Faded || idle ? Idle : low ? Red : Cream);
            var place = new Point(x - main.WidthIncludingTrailingWhitespace / 2, y - main.Height / 2 - 1);
            var shape = main.BuildGeometry(place);
            canvas.DrawGeometry(null, Outline, shape);
            canvas.DrawText(main, place);
            return shape;
        }

        FormattedText Format(string line, double points, Brush color, Typeface? face = null) =>
            new(line, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face ?? Bold, points * 96 / 72, color, dpi);

        double Text(string line, double points, double x, double y, Brush brush, bool left = false, bool right = false, Pen? outline = null, Typeface? face = null)
        {
            if (line == "") return 0;
            var main = Format(line, points, brush, face);
            var place = left ? new Point(x, y - 1) : new Point(x - main.WidthIncludingTrailingWhitespace / (right ? 1 : 2), y - main.Height / 2 - 1);
            if (outline != null)
            {
                canvas.DrawGeometry(null, outline, main.BuildGeometry(place));
                canvas.DrawText(main, place);
                return main.Width;
            }
            var edge = Format(line, points, Halo, face);
            foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) }) canvas.DrawText(edge, new Point(place.X + dx, place.Y + dy));
            canvas.DrawText(main, place);
            return main.Width;
        }
    }

    /// <summary>A blur is slow, so it is made once into a picture. Twice over itself, or it would be too weak.</summary>
    private void Shine(DrawingVisual target, Rect area, double radius, Action<DrawingContext> draw)
    {
        var soft = new DrawingVisual { Effect = new BlurEffect { Radius = radius * dpi, RenderingBias = RenderingBias.Quality } };
        using (var light = soft.RenderOpen())
        {
            light.PushTransform(new MatrixTransform(dpi, 0, 0, dpi, -area.X * dpi, -area.Y * dpi));
            draw(light);
        }
        var picture = new RenderTargetBitmap((int)Math.Ceiling(area.Width * dpi), (int)Math.Ceiling(area.Height * dpi), 96, 96, PixelFormats.Pbgra32);
        picture.Render(soft);
        picture.Render(soft);
        picture.Freeze();
        using var canvas = target.RenderOpen();
        canvas.DrawImage(picture, new Rect(area.X, area.Y, picture.PixelWidth / dpi, picture.PixelHeight / dpi));
    }

    private static Pen Frozen(Pen pen)
    {
        pen.Freeze();
        return pen;
    }

    /// <summary>One steam engine with its two vessels. The second one stands in a mirror: its own coordinates are the same.</summary>
    private sealed class Engine
    {
        private readonly Water tank, boiler;
        private readonly Part weeklyAlarm, shortAlarm, warmth, ember, steam, spent, piston, rod;
        private readonly Part[] bubbles, risers, drops, flames, cores, puffs;
        private readonly Part evenWeekly, evenShort;
        private readonly DrawingVisual stream = new(), scale = new();
        private readonly DrawingVisual noWeek = new(), noHours = new();
        private readonly ContainerVisual below;
        private readonly bool mirrored;
        private double scaled;
        private readonly MatrixTransform pouring = new();

        /// <summary>Layers under the card, over it and over the wheel.</summary>
        public ContainerVisual Below { get; } = new();
        public ContainerVisual Over { get; } = new();
        public ContainerVisual Rods { get; } = new();

        public Engine(CardArt art, bool mirrored)
        {
            this.mirrored = mirrored;
            if (mirrored) Below.Transform = Over.Transform = Rods.Transform = new MatrixTransform(-1, 0, 0, 1, CardArt.Wide, 0);
            // Everything under the card shows only through its two holes.
            below = new ContainerVisual { Clip = new RectangleGeometry(new Rect(16, 14, 117, 139)) };
            Below.Children.Add(below);
            tank = new Water(art, CardArt.TankGlass, below);
            risers = Many(6, below, art.Bubble);
            below.Children.Add(scale);
            evenWeekly = Add(below, art.Even);
            Dim(CardArt.TankGlass);
            weeklyAlarm = Add(below, art.Alarm);
            boiler = new Water(art, CardArt.BoilerGlass, below);
            bubbles = Many(7, below, art.Bubble);
            evenShort = Add(below, art.Even);
            using (var canvas = stream.RenderOpen()) canvas.DrawRectangle(art.Foam, null, new Rect(-1.7, 0, 3.4, 1));
            (stream.Opacity, stream.Transform) = (0, pouring);
            below.Children.Add(stream);
            drops = Many(5, below, art.Drop);
            Dim(CardArt.BoilerGlass);
            shortAlarm = Add(below, art.Alarm);
            foreach (var (visual, glass) in new[] { (noWeek, CardArt.TankGlass), (noHours, CardArt.BoilerGlass) })
            {
                using (var canvas = visual.RenderOpen()) canvas.DrawRectangle(Matte, null, glass);
                below.Children.Add(visual);
            }
            warmth = Add(Over, art.Heat);
            flames = new Part[5];
            cores = new Part[5];
            for (var i = 0; i < 5; i++) (flames[i], cores[i]) = (Add(Over, art.Flame), Add(Over, art.Core));
            Add(Over, art.Grate).Show(1);
            ember = Add(Over, art.Ember);
            puffs = Many(6, Over, art.Puff[mirrored ? 1 : 0]);
            (steam, spent) = (Add(Over, art.Steam[mirrored ? 1 : 0]), Add(Over, art.Steam[mirrored ? 1 : 0]));
            (piston, rod) = (Add(Rods, art.Piston), Add(Rods, art.Rod));
            piston.Show(1);
            rod.Show(1);
        }

        /// <param name="held">1: the rod is on the wheel. 0: it hangs down and the piston stands.</param>
        public void Turn(double angle, double held)
        {
            const double parked = Machine.WheelX - Machine.Crank - Machine.Rod;
            var (x, y, slide, _) = Machine.Linkage(mirrored ? Math.PI - angle : angle);
            var lean = Math.Asin((y - Machine.WheelY) / Machine.Rod);
            lean += (Math.Asin((CardArt.Ground - 9 - Machine.WheelY) / Machine.Rod) - lean) * (1 - held);
            slide += (parked - slide) * (1 - held);
            var (head, along, across) = (slide - Machine.PistonRod, Math.Cos(lean), Math.Sin(lean));
            piston.Place(1, 0, 0, 1, head, Machine.WheelY);
            rod.Place(along, across, -across, along, slide, Machine.WheelY);
            steam.Place(Math.Max(.1, head - 140) / 30, 0, 0, 1, 137.5, Machine.WheelY);
            spent.Place(Math.Max(.1, 164 - head) / 30, 0, 0, 1, head + 2.5, Machine.WheelY);
        }

        /// <param name="angle">Of the wheel, as this engine sees it.</param>
        /// <summary>Water, fire and steam. They may be drawn less often than the wheel.</summary>
        public void Flow(Machine machine, double angle, double held, ServiceLimits limits, double ratio, long now)
        {
            var (row, blocked) = (limits.Now, limits.Blocked);
            Fade(below, limits.Age(now) != null ? .5 : 1);
            Fade(noWeek, row.Weekly == null ? 1 : 0); // Grey glass: not known, which is not the same as empty.
            Fade(noHours, row.Short == null ? 1 : 0);
            var lit = row.Short > 0 && !blocked && held > 0;
            var level = blocked ? 0 : LimitModel.Boiler(row.Weekly, machine.Shown(row.Short), ratio);
            var heat = lit ? Math.Pow(Math.Clamp(machine.Rpm / 48, 0, 1), .8) : 0;
            var pressure = Math.Clamp(machine.Rpm / 12, 0, 1) * held;
            var wave = machine.Wave;
            Divide(ratio);
            var calm = 1 - pressure; // At rest the water still bubbles a little.
            Boil(risers, tank.Draw(row.Weekly, .9, wave * .55), 70, 30, 13, row.Weekly > 0 ? .3 + .15 * pressure : 0, wave * .8);
            // The height of the waves changes in steps, so that their pictures are not made again in every frame.
            var surface = boiler.Draw(level, Math.Round((.7 + 1.3 * heat) * 5) / 5, wave);
            Boil(bubbles, surface, 151, 36, 9.3, lit && level > 6 ? .745 * heat + .4 * calm : 0, wave);
            Pour(machine, surface);
            var (week, hours) = (row.Weekly == null ? null : LimitModel.Even(row.WeeklyReset, now, LimitModel.Week),
                row.Short == null ? null : LimitModel.Even(row.ShortReset, now, LimitModel.FiveHours));
            Mark(evenWeekly, CardArt.TankGlass, week);
            Mark(evenShort, CardArt.BoilerGlass, hours);
            tank.Lack(week, row.Weekly);
            boiler.Lack(hours, level);
            Light(weeklyAlarm, row.Weekly, machine.FlashOf(weekly: true), 74, 42, 52, 28);
            Light(shortAlarm, row.Short, machine.FlashOf(weekly: false), 73, 130, 42, 21);
            warmth.Place((30 + 22 * heat) / 52, 0, 0, (13 + 8 * heat) / 21, 73, 163);
            warmth.Show(lit ? (80 + 110 * heat) / 255 * held : 0);
            ember.Show(lit ? (90 + 150 * heat) / 255 * held : 0);
            for (var i = -2; i <= 2; i++)
            {
                var flick = Math.Sin(wave * (2.1 + i * .23) + i * 2.4);
                var tall = held * (1 - Math.Abs(i) * .17) * (5 + 11 * heat + flick * (.6 + 2.2 * heat));
                var lean = Math.Sin(wave * 1.3 + i) * (.5 + 1.8 * heat);
                Burn(flames[i + 2], i, 2.6 + 2.1 * heat, tall, lean);
                Burn(cores[i + 2], i, 1.4 + 1.1 * heat, tall * .58, lean * .5);
            }
            var (right, left) = Machine.Strokes(angle);
            for (var i = 0; i < puffs.Length; i++)
            {
                // One puff of three clouds when the piston has squeezed this half to the end.
                var top = i < 3;
                var age = Math.Clamp(((top ? right : left) - .46 - i % 3 * .035) / .46, 0, 1);
                var curl = Math.Sin(i * 2.2 + age * 3) * 2 * age;
                if (top) puffs[i].Place((3 + 5.8 * age) / 10.5, 0, 0, (2.7 + 5 * age) / 9.3, 176 + 19 * age, 107 - 11 * age * age + curl);
                else puffs[i].Place((2.7 + 4 * age) / 10.5, 0, 0, (2.4 + 3.6 * age) / 9.3, 128 - 11 * age, 149 - 3 * age * age + curl / 2);
                puffs[i].Show(pressure * .95 * (1 - age) * Math.Clamp(age * 9, 0, 1));
            }
            steam.Show((25 + 135 * pressure * Squeezed(left)) / 255);
            spent.Show((25 + 135 * pressure * Squeezed(right)) / 255);

            // The steam gets denser in front of the piston and is gone with the puff.
            static double Squeezed(double stroke) => stroke < .48 ? stroke / .48 : Math.Max(0, 1 - (stroke - .48) / .08);

            void Burn(Part part, int i, double width, double tall, double lean)
            {
                part.Place(width / 5, 0, -lean / 18, tall / 18, 73 + i * (5 + 3.4 * heat), CardArt.Ground - 2);
                part.Show(lit ? 1 : 0);
            }
        }

        /// <summary>Tinted glass: the motion behind it stays seen but does not compete with the numbers on it. Alarm lights stay above it.</summary>
        private void Dim(Rect glass)
        {
            var tint = new DrawingVisual();
            using (var canvas = tint.RenderOpen()) canvas.DrawRectangle(Tint, null, glass);
            below.Children.Add(tint);
        }

        private static void Boil(Part[] bubbles, double surface, double bottom, double left, double step, double strength, double wave)
        {
            if (surface > bottom - 8) strength = 0; // Too shallow to see anything.
            for (var i = 1; i <= bubbles.Length; i++)
            {
                var age = (wave * .16 * (1 + i % 3 * .35) + i * .37) % 1;
                var size = (.8 + age * 1.1) / 1.9;
                bubbles[i - 1].Place(size, 0, 0, size, left + i * step + Math.Sin(wave + i) * 1.5, bottom - (bottom - surface) * age);
                bubbles[i - 1].Show(strength * Math.Sin(age * Math.PI));
            }
        }

        private void Pour(Machine machine, double surface)
        {
            var part = machine.Refill;
            var (head, tail) = (Math.Clamp((part - .12) / .12, 0, 1), Math.Clamp((part - .64) / .16, 0, 1));
            var flows = machine.Refilling && head > tail;
            var length = Math.Max(1, surface - 114);
            if (flows) pouring.Matrix = new Matrix(1, 0, 0, length * (head - tail), CardArt.Inlet + 3, 114 + length * tail);
            stream.Opacity = flows ? 1 : 0;
            var splash = machine.Refilling && part is > .24 and < .77;
            for (var i = -2; i <= 2; i++)
            {
                drops[i + 2].Show(splash ? .86 : 0);
                if (splash) drops[i + 2].Place(1, 0, 0, 1, CardArt.Inlet + 3 + i * 3.4, surface - Math.Abs(Math.Sin(machine.Phase * 21 + i * 1.7)) * 6);
            }
        }

        /// <summary>Divisions at the right end of the tank: each is one full 5-hour boiler.</summary>
        private void Divide(double ratio)
        {
            if (ratio == scaled) return;
            scaled = ratio;
            using var canvas = scale.RenderOpen();
            if (ratio < .04) return; // Too many to tell them apart.
            var (glass, radius) = (CardArt.TankGlass, CardArt.TankGlass.Height / 2);
            var (dark, light) = (new Pen(Palette.Solid(6, 14, 20, 150), 3), new Pen(Palette.Solid(255, 244, 219, 215), 1.4));
            for (var part = ratio; part < .999; part += ratio)
            {
                var up = glass.Height * (part - .5);
                var (right, y) = (glass.Right - radius + Math.Sqrt(radius * radius - up * up), glass.Top + radius - up);
                canvas.DrawLine(dark, new Point(right - 11, y), new Point(right, y));
                canvas.DrawLine(light, new Point(right - 10, y), new Point(right, y));
            }
        }

        /// <summary>The level of an even use. The vessel itself cuts the line at its walls.</summary>
        private static void Mark(Part part, Rect glass, double? even)
        {
            if (even is { } value) part.Place(1, 0, 0, 1, glass.Left + glass.Width / 2, glass.Bottom - glass.Height * value / 100);
            part.Show(even == null ? 0 : 1);
        }

        private static void Light(Part part, double? value, double flash, double x, double y, double width, double height)
        {
            part.Place(width / 46, 0, 0, height / 36, x, y);
            part.Show(value <= 10 ? (95 + 120 * flash) / 255 : 0);
        }
    }

    private sealed class Part : DrawingVisual
    {
        private readonly MatrixTransform place = new();
        private double shown;
        private Matrix placed;

        public Part(CardArt.Sprite sprite)
        {
            using (var canvas = RenderOpen()) canvas.DrawImage(sprite.Image, sprite.Area);
            (Transform, Opacity) = (place, 0);
        }

        public void Place(double m11, double m12, double m21, double m22, double x, double y)
        {
            var next = new Matrix(m11, m12, m21, m22, x, y);
            if (next == placed) return;
            placed = next;
            if (shown > 0) place.Matrix = placed;
        }

        /// <summary>What cannot be seen is not moved either.</summary>
        public void Show(double opacity)
        {
            if (opacity < .004) opacity = 0;
            if (opacity == shown) return;
            if (shown == 0) place.Matrix = placed;
            Opacity = shown = opacity;
        }
    }

    /// <summary>Glass and two lines of waves. Their pictures are made again only when the level changes.</summary>
    private sealed class Water
    {
        private readonly CardArt art;
        private readonly Rect vessel;
        private static readonly Brush Missing = Palette.Solid(255, 190, 96, 52);
        private readonly DrawingVisual lack = new(), behind = new(), before = new();
        private (double From, double To) lacking;
        private (double Level, double Height)? made;

        public Water(CardArt art, Rect vessel, ContainerVisual parent)
        {
            (this.art, this.vessel) = (art, vessel);
            var glass = new DrawingVisual();
            using (var canvas = glass.RenderOpen()) canvas.DrawRectangle(art.Glass, null, vessel);
            foreach (var visual in new[] { glass, lack, behind, before }) parent.Children.Add(visual);
        }

        /// <summary>Tints the place of the water that an even use would have left. Drawn again only when it can be seen.</summary>
        public void Lack(double? even, double? value)
        {
            var next = even > value ? (Math.Round(value.Value, 1), Math.Round(even.Value, 1)) : (0, 0);
            if (next == lacking) return;
            lacking = next;
            using var canvas = lack.RenderOpen();
            if (next.Item2 <= next.Item1) return;
            var (top, bottom) = (Height(next.Item2), Math.Min(vessel.Bottom, Height(next.Item1) + 2)); // The waves cover the edge.
            canvas.DrawRectangle(Missing, null, new Rect(vessel.Left, top, vessel.Width, bottom - top));

            double Height(double percent) => vessel.Bottom - vessel.Height * percent / 100;
        }

        /// <returns>Height of the surface on the card.</returns>
        public double Draw(double? value, double height, double wave)
        {
            var level = value ?? 0;
            if (made != (level, height))
            {
                made = (level, height);
                var (back, front) = level > 0 ? art.Waves(vessel, level, height) : default;
                Fill(behind, back);
                Fill(before, front);
            }
            if (level <= 0) return vessel.Bottom;
            behind.Offset = new Vector(Shift(-wave + 2), 0);
            before.Offset = new Vector(Shift(1.25 * wave + 4), 0);
            return vessel.Top + vessel.Height * (1 - level / 100);

            double Shift(double phase)
            {
                var part = phase / (2 * Math.PI);
                return -(part - Math.Floor(part)) * CardArt.WaveLength(vessel);
            }
            static void Fill(DrawingVisual visual, CardArt.Sprite? sprite)
            {
                using var canvas = visual.RenderOpen();
                if (sprite != null) canvas.DrawImage(sprite.Image, sprite.Area);
            }
        }
    }
}
