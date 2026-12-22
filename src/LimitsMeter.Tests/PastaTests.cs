using LimitsMeter.App.Pasta;
using LimitsMeter.Core;
using LimitsMeter.Core.Pasta;
using SkiaSharp;

namespace LimitsMeter.Tests;

public sealed class PastaTests
{
    private static readonly Portion Usual = new(60, 50, 5000, 150, .4, null, .2);
    private static readonly CostumeInfo Plain = Script.Costumes[^1];

    [Fact]
    public void The_first_state_that_fits_wins()
    {
        Assert.Equal(State.Eats, Rules.StateOf(Usual));
        Assert.Equal(State.NoData, Rules.StateOf(Usual with { Week = null, Short = null }));
        Assert.Equal(State.WeekOver, Rules.StateOf(Usual with { Week = 0, Short = 0 }));
        Assert.Equal(State.ShortOver, Rules.StateOf(Usual with { Short = 0, Age = 500 }));
        Assert.Equal(State.Stale, Rules.StateOf(Usual with { Age = 120 }));
        Assert.Equal(State.Idle, Rules.StateOf(Usual with { Pace = null, Week = 5 }));
        Assert.Equal(State.LowWeek, Rules.StateOf(Usual with { Week = 10, Short = 10 }));
        Assert.Equal(State.LowShort, Rules.StateOf(Usual with { Short = 10 }));
        Assert.Equal(State.Eats, Rules.StateOf(Usual with { Short = null })); // One limit is enough.
    }

    [Fact]
    public void Numbers_run_down_between_polls_but_never_invent_zero()
    {
        Assert.Equal(49.9, Rules.Glide(50, 50, .6, 10), 6);
        Assert.Equal(49.1, Rules.Glide(49.1, 50, .6, 100), 6); // Not further than the rounding of the service.
        Assert.Equal(.1, Rules.Glide(.3, 1, 5, 100), 6);
        Assert.Equal(0, Rules.Glide(.3, 0, 5, 1));
        Assert.InRange(Rules.Glide(50, 48, .1, 1), 48, 49);
        Assert.InRange(Rules.Glide(5, 100, .1, .1), 6, 100);
        Assert.Equal(new Drum(70, 0, 9, 0), Rules.DrumOf(70));
        var rolling = Rules.DrumOf(69.91);
        Assert.Equal((69, 0, 9), (rolling.Whole, rolling.Tenth, rolling.Next));
        Assert.InRange(rolling.Roll, .6, .7);
    }

    [Fact]
    public void Tells_time_and_balance_in_words()
    {
        Assert.Equal(["3 дн 10 ч", "2 ч 14 мин", "5 мин", "1 дн", "--"], new double?[] { 4920, 134, 4.2, 1440, null }.Select(Rules.Wait));
        Assert.Equal(("можно быстрее", true), (Rules.BalanceOf(55, 50)!.Value.Text, Rules.BalanceOf(55, 50)!.Value.Fits));
        Assert.Equal(("ровно", true), (Rules.BalanceOf(48, 50)!.Value.Text, Rules.BalanceOf(48, 50)!.Value.Fits));
        Assert.Equal(("слишком быстро", false), (Rules.BalanceOf(47, 50)!.Value.Text, Rules.BalanceOf(47, 50)!.Value.Fits));
        Assert.Equal("слишком быстро", (Rules.BalanceOf(80, 50)!.Value with { Ends = true }).Text); // The reserve will not last.
        Assert.Equal("потрачено лишнее", (Rules.BalanceOf(40, 50)!.Value with { Rests = true }).Text);
        Assert.Null(Rules.BalanceOf(47, Rules.Even(null, 300)));
    }

    [Theory]
    [InlineData("2026-12-20", Costume.Santa)]
    [InlineData("2027-01-07", Costume.Santa)]
    [InlineData("2027-01-08", Costume.None)]
    [InlineData("2026-10-25", Costume.Chef)]
    [InlineData("2026-10-31", Costume.Halloween)]
    [InlineData("2027-04-12", Costume.Space)]
    public void Costumes_follow_the_calendar(string day, Costume expected) => Assert.Equal(expected, Rules.CostumeOf(DateTime.Parse(day)).Id);

    [Fact]
    public void Shots_go_in_order_and_a_costume_brings_its_tool()
    {
        var santa = Script.Costumes[0];
        var round = Enumerable.Range(0, 11).Select(n => Rules.ShotOf(Script.Eats, n, santa).Shot.Tool).ToArray();
        Assert.Equal([Tool.Fork, Tool.Fork, Tool.Hands, Tool.Foot, Tool.CandyCane, Tool.Ladle, Tool.Pitchfork, Tool.Fork, Tool.Racket, Tool.Plunger, Tool.Hands], round);
        Assert.True(Rules.ShotOf(Script.Eats, 22, Plain).Opening);
        Assert.False(Rules.ShotOf(Script.Eats, 23, Plain).Opening);
        Assert.All(Enumerable.Range(0, 30), n => Assert.Equal(2, Rules.GlitchesOf(n, 2).Length));
        Assert.All(Enumerable.Range(0, 30), n => Assert.True(Assert.Single(Rules.GlitchesOf(n, 1)) <= Glitch.Eyes));
        Assert.Empty(Rules.GlitchesOf(5, 0));
        Assert.Equal(("bat", "cat"), (Rules.EaterOf("nobody", Service.Antigravity), Rules.EaterOf("cat", Service.Codex)));
    }

    [Fact]
    public void Dry_pasta_is_tried_once_and_then_he_waits()
    {
        var director = new Director();
        director.Settle(Usual);
        var empty = Usual with { Short = 0 };
        Run(director, empty, 1);
        Assert.Equal((Pose.Eats, Tool.Bottle), (Look(director, empty).Pose, Look(director, empty).Tool));
        Run(director, empty, 9);
        Assert.Equal(Pose.Waits, Look(director, empty).Pose);
        Assert.Equal(1 / 6.0, director.Period(empty));

        var late = new Director(); // The program has been started when it was over long ago.
        late.Settle(empty);
        Assert.Equal(Pose.Waits, Look(late, empty).Pose);
    }

    [Fact]
    public void Resets_and_the_end_of_the_week_are_played()
    {
        var director = new Director();
        director.Settle(Usual with { Week = 1, Short = 40 });
        var over = Usual with { Week = 0 };
        Run(director, over, .1);
        Assert.Equal(Happening.Unmask, Look(director, over).Event);
        Run(director, over, 5);
        Assert.Equal(Pose.Gone, Look(director, over).Pose);
        var renewed = Usual with { Week = 100, Short = 100 };
        Run(director, renewed, .2);
        Assert.Equal((Happening.RefillWeek, Pose.Cheers), (Look(director, renewed).Event, Look(director, renewed).Pose));
        Run(director, renewed, 5);
        Assert.Null(Look(director, renewed).Event);
        Assert.InRange(director.Week!.Value, 99, 100);
        Run(director, renewed with { Short = 90 }, 60);
        Run(director, renewed, .2);
        Assert.Equal(Happening.RefillShort, Look(director, renewed).Event);
    }

    [Fact]
    public void Old_numbers_stop_the_film()
    {
        var director = new Director();
        director.Settle(Usual);
        var old = Usual with { Age = 200 };
        Run(director, old, 3);
        Assert.Equal((Pose.Frozen, null, 50), (Look(director, old).Pose, director.Period(old), director.Short));
    }

    [Fact]
    public void One_eater_has_two_bowls_and_masks_for_the_second()
    {
        var (juggler, rests) = (new Juggler(), Usual with { Pace = null });
        Go(3, Usual, rests);
        var (film, left, right) = Show(Usual, rests);
        Assert.Equal((Pose.Eats, 0, false, true), (film.Pose, film.Guise!.On, film.Guise.Right, film.UpsideDown)); // From his own bowl as he is.
        Assert.Equal((Pose.Eats, Pose.Idle), (left.Pose, right.Pose));

        Go(6, rests, Usual);
        (film, left, right) = Show(rests, Usual);
        Assert.Equal((Pose.Eats, 1, true, false), (film.Pose, film.Guise!.On, film.Guise.Right, film.UpsideDown));
        Assert.Equal((Pose.Idle, Pose.Eats), (left.Pose, right.Pose));

        var seen = new HashSet<(string Mask, bool Right)>();
        for (var i = 0; i < 600; i++)
        {
            Go(.1, Usual, Usual);
            (film, left, right) = Show(Usual, Usual);
            Assert.False(left.Pose == Pose.Eats && right.Pose == Pose.Eats); // He has one mouth.
            if (film.Pose != Pose.Eats) continue;
            Assert.Equal(film.Guise!.Right ? (1, 1, false) : (0, 0, true), (film.Guise.On, film.Guise.Turn, film.UpsideDown));
            seen.Add((film.Guise.Right ? film.Guise.Mask : "", film.Guise.Right));
        }
        Assert.Equal(3, seen.Count); // His own face and both masks.

        Go(12, rests, rests);
        film = Show(rests, rests).Film;
        Assert.Equal((Pose.Idle, 0), (film.Pose, film.Guise!.On));
        var over = rests with { Week = 0 };
        Go(6, over, rests);
        Assert.Equal(Pose.Idle, Show(over, rests).Film.Pose); // The other bowl is not empty yet.
        Go(1, over, over);
        Assert.Equal(Pose.Unmasks, Show(over, over).Film.Pose);
        Go(6, over, over);
        Assert.Equal(Pose.Gone, Show(over, over).Film.Pose);

        void Go(double seconds, Portion own, Portion other)
        {
            for (var passed = 0.0; passed < seconds; passed += 1 / 12.0) juggler.Step(1 / 12.0, own, other);
        }
        (Frame Film, Frame Left, Frame Right) Show(Portion own, Portion other) => juggler.Frames(own, other, Plain, "bat", "shaggy", "monitor");
    }

    /// <summary>
    /// Every eater, costume, tool, glitch and pose can be drawn. With PASTA_SHEET the pictures are left in that file to look at.
    /// </summary>
    [Fact]
    public void Everything_can_be_drawn()
    {
        var eats = Rules.Plate(Usual);
        var usual = new Frame(State.Eats, Pose.Eats, null, .59, 1.1, Tool.Fork, Camera.Middle, [], eats.Pasta, eats.Sauce, Costume.None, "shaggy", false);
        var frames = new List<Frame>();
        frames.AddRange(Script.Eaters.Select(eater => usual with { Eater = eater.Id }));
        frames.AddRange(Enum.GetValues<Tool>().SelectMany(tool => new[] { usual with { Tool = tool }, usual with { Tool = tool, Part = .25, Eater = "monitor" } }));
        frames.AddRange(Enum.GetValues<Costume>().Select((costume, i) => usual with { Costume = costume, Eater = new[] { "shaggy", "monitor", "bat" }[i % 3], UpsideDown = i % 3 == 2 }));
        frames.AddRange(Enum.GetValues<Glitch>().Select(glitch => usual with { Glitches = [glitch] }));
        frames.AddRange(Enum.GetValues<Camera>().Select(camera => usual with { Camera = camera }));
        frames.AddRange(new[] { Pose.Bars, Pose.Gone, Pose.Waits, Pose.Frozen, Pose.Idle }.Select(pose => usual with { Pose = pose, Part = pose == Pose.Frozen ? .52 : 0 }));
        frames.AddRange(Enum.GetValues<Happening>().Select(happening => usual with { Event = happening, Pose = happening == Happening.Unmask ? Pose.Unmasks : Pose.Cheers }));

        const int columns = 10, width = 360, height = 225;
        var rows = (frames.Count + columns - 1) / columns;
        using var sheet = SKSurface.Create(new SKImageInfo(columns * width, rows * height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var one = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new Canvas { Target = one.Canvas };
        using var sprites = new Sprites(1.5);
        var art = new Art(canvas, sprites);
        var director = new Director();
        director.Settle(Usual);
        var seen = new HashSet<string>();
        for (var i = 0; i < frames.Count; i++)
        {
            var service = (Service)(i % 3);
            var card = new Card(service, $"{service}", new App.Settings().Of(service).Color, Usual, 60, 50, "Расход в пределах графика", NoteKind.None);
            art.Table(card, frames[i], .75);
            art.Film(frames[i], one, .75);
            art.Border(card.Color, width, height, .75);
            canvas.Finish();
            using var picture = one.Snapshot();
            sheet.Canvas.DrawImage(picture, i % columns * width, i / columns * height, new SKSamplingOptions(SKFilterMode.Nearest));
            using var film = one.Snapshot(new SKRectI(225, 40, width, height));
            using var pixels = SKBitmap.FromImage(film);
            seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels.GetPixelSpan())));
        }
        // The wide card: every costume, with the mask aside, on its way and on the face.
        using var wide = SKSurface.Create(new SKImageInfo(579, 249, SKColorType.Bgra8888, SKAlphaType.Premul));
        canvas.Target = wide.Canvas;
        var pictures = new HashSet<string>();
        foreach (var costume in Enum.GetValues<Costume>())
            foreach (var on in new[] { 0, .5, 1 })
            {
                var card = new Card(Service.Antigravity, "Antigravity", "#7F9BE8", Usual, 60, 50, "Расход в пределах графика", NoteKind.None);
                var frame = usual with { Costume = costume, Eater = "bat", UpsideDown = true, Pose = on == .5 ? Pose.Idle : Pose.Eats, Guise = new("shaggy", "monitor", false, on, on == 1 ? 1 : 0, on == 1) };
                art.Wide(card, card, frame, frame, .75);
                art.Film(frame, wide, .75);
                canvas.Finish();
                using var picture = wide.Snapshot();
                using var pixels = SKBitmap.FromImage(picture);
                pictures.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels.GetPixelSpan())));
            }
        Assert.Equal(18, pictures.Count);
        Assert.True(seen.Count > frames.Count * 2 / 3, $"Only {seen.Count} different pictures of {frames.Count}");
        if (Environment.GetEnvironmentVariable("PASTA_SHEET") is not { Length: > 0 } file) return;
        using var all = sheet.Snapshot();
        using var png = all.Encode(SKEncodedImageFormat.Png, 90);
        File.WriteAllBytes(file, png.ToArray());
    }

    private static void Run(Director director, Portion data, double seconds)
    {
        for (var passed = 0.0; passed < seconds; passed += 1 / 12.0) director.Step(1 / 12.0, data);
    }

    private static Frame Look(Director director, Portion data) => director.Frame(data, Plain, "shaggy", false);
}
