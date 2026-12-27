using LimitsMeter.Core;

// The tests of polling change the environment of the whole process.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace LimitsMeter.Tests;

public class ModelTests
{
    private LimitModel model = new();
    private long now = 1000;

    private (int Interval, List<LimitAlert> Alerts) Accept(Reading? codex)
    {
        now += 60;
        return model.Accept(codex == null ? null : new Dictionary<Service, Reading> { [Service.Codex] = codex }, now);
    }

    private static Reading Row(double weekly, double shorter, long? weeklyReset = null, long? shortReset = null) =>
        new(weekly, weeklyReset, shorter, shortReset, State: ReadingState.Ok);

    private static Dictionary<Service, long> Wrote(long ago) => new() { [Service.Codex] = ago };
    private ServiceLimits Codex => model[Service.Codex];

    [Fact]
    public void Quiet_polls_become_rare_and_a_drop_brings_them_back()
    {
        Assert.Equal([60, 120, 120, 300, 300, 600], Enumerable.Range(0, 6).Select(_ => Accept(Row(80, 50)).Interval));
        Assert.Equal(60, Accept(Row(80, 46)).Interval);
        Assert.Equal(4 / 6.0, Codex.Pace(now)!.Value, 9); // 4% in the 6 minutes measured.
    }

    [Fact]
    public void Two_engines_turn_one_wheel()
    {
        var twin = new Twin();
        var alone = Speed(1, null);
        Assert.Equal((1, 0), (twin.Held(false), twin.Held(true))); // The second one has let the wheel go.
        Assert.True(Speed(1, .5) > alone);
        Assert.Equal((1, 1), (twin.Held(false), twin.Held(true)));
        Assert.Equal(Machine.RpmFor(.5), Speed(null, .5), 6);
        Assert.Equal((0, 1), (twin.Held(false), twin.Held(true)));
        Assert.Equal(0, Speed(null, null));
        Assert.Equal((0, 1, false), (twin.Held(false), twin.Held(true), twin.Moving)); // At rest nothing changes.
        twin.Aim(1, null);
        Assert.True(twin.Moving);
        twin.Settle();
        Assert.Equal((1, 0), (twin.Held(false), twin.Held(true)));

        double Speed(double? own, double? other)
        {
            twin.Aim(own, other);
            for (var i = 0; i < 100; i++) twin.Step(.05);
            return twin.Wheel.Rpm;
        }
    }

    [Fact]
    public void Antigravity_shows_the_group_that_is_spent()
    {
        ServiceLimits Shown() => model[Service.Antigravity];
        List<LimitAlert> Both(double own, double? other)
        {
            now += 60;
            return model.Accept(new Dictionary<Service, Reading> { [Service.Antigravity] = Row(own, 100) with { Other = other is { } left ? Row(left, 100) : null } }, now).Alerts;
        }

        Both(50, 60);
        Assert.Equal((true, false, 50), (model.Grouped, model.Turned, Shown().Now.Weekly));
        Both(50, 59);
        Assert.Equal((true, 59, LimitModel.OtherGroup), (model.Turned, Shown().Now.Weekly, Shown().Now.Account));
        Assert.NotNull(Shown().Pace(now));
        Both(50, 59);
        Assert.True(model.Turned); // Rest is no reason to turn back.
        Both(47, 58);
        Assert.False(model.Turned); // Both are spent: the one that goes faster.
        Assert.Equal(new LimitAlert(Service.Antigravity, true, 9, Other: false), Assert.Single(Both(9, 58)));
        Assert.Equal(new LimitAlert(Service.Antigravity, true, 8, Other: true), Assert.Single(Both(9, 8)));
        Assert.True(model.Turned);
        Assert.Equal(8, Shown().Now.Weekly);
        model.Accept(null, now += 60);
        Assert.Equal((true, 8), (model.Turned, Shown().Now.Weekly)); // One failed poll changes nothing.
        Both(9, null); // An older program tells only about its own models.
        Assert.Equal((false, false, 9), (model.Grouped, model.Turned, Shown().Now.Weekly));
    }

    [Fact]
    public void One_alert_for_one_low_period()
    {
        Assert.Empty(Accept(Row(11, 11)).Alerts);
        Assert.Equal(2, Accept(Row(10, 10)).Alerts.Count);
        Assert.Empty(Accept(null).Alerts);
        Assert.Empty(Accept(Row(9, 9)).Alerts);
        Accept(Row(9, 100));
        Assert.Equal(9, Codex.RefilledFrom);
        Assert.Equal(new LimitAlert(Service.Codex, false, 10), Assert.Single(Accept(Row(9, 10)).Alerts));
    }

    [Fact]
    public void A_new_window_that_starts_low_is_a_new_period()
    {
        Accept(Row(50, 9, 90000, 9000));
        Assert.Empty(Accept(Row(50, 8, 90060, 9060)).Alerts); // The same reset, reported a minute later.
        Assert.Equal(1 / 3.0, Codex.Pace(now)!.Value, 9);
        Assert.Single(Accept(Row(50, 8, 90060, 9060 + 18000)).Alerts);
    }

    [Fact]
    public void Nothing_left_for_the_week_stops_everything()
    {
        Accept(Row(1, 42));
        Accept(Row(0, 42));
        Assert.True(Codex.Blocked);
        Assert.Null(Codex.Pace(now));
        Accept(Row(20, 100));
        Assert.False(Codex.Blocked);
    }

    [Fact]
    public void Whole_percents_still_give_a_pace_while_somebody_works()
    {
        Assert.True(model.Activity(Wrote(5), now));
        Assert.False(model.Activity(Wrote(5), now));
        for (var i = 0; i < 10; i++)
        {
            model.Activity(Wrote(5), now);
            Assert.Equal(60, Accept(Row(50, i < 5 ? 40 : 39)).Interval);
        }
        Assert.InRange(Codex.Pace(now)!.Value, .08, .2);
        Assert.Null(model[Service.Claude].Pace(now));
        model.Activity(Wrote(900), now);
        Assert.Null(Codex.Pace(now));
        for (var i = 0; i < 6; i++) Accept(Row(50, 39));
        Assert.Equal(600, Accept(Row(50, 39)).Interval);
        Assert.True(model.Activity(Wrote(1), now));
        Assert.Equal(60, Accept(Row(50, 39)).Interval);
    }

    [Fact]
    public void An_older_answer_or_a_wrong_number_is_not_shown()
    {
        Accept(Row(50, 50) with { Observed = 500 });
        Accept(Row(60, 60) with { Observed = 400 });
        Assert.Equal(50, Codex.Now.Weekly);
        Accept(Row(101, -1));
        Assert.Equal((null, null), (Codex.Now.Weekly, Codex.Now.Short));
    }

    [Fact]
    public void The_same_answer_once_more_does_not_look_fresh()
    {
        var row = Row(50, 40, now + 90000, now + 15000) with { Observed = now };
        Accept(row);
        now += 10740;
        Accept(row);
        Assert.Equal((50, 40), (Codex.Now.Weekly, Codex.Now.Short));
        Assert.Null(Codex.Age(now)); // The slowest schedule is not an old number.
        now += 60;
        Accept(row);
        Assert.Equal(10980, Codex.Age(now));
        Accept(row with { Observed = now });
        Assert.Null(Codex.Age(now));
    }

    [Fact]
    public void The_tank_holds_what_is_not_in_the_boiler()
    {
        Assert.Equal(75, LimitModel.Boiler(49, 75, .2));
        Assert.Equal(50, LimitModel.Boiler(10, 100, .2)!.Value, 6);
        Assert.Equal(5, LimitModel.Boiler(1, 50, .2)!.Value, 6);
        Assert.Equal(0, LimitModel.Boiler(0, 42, .2));
        Assert.Equal(60, LimitModel.Boiler(null, 60, .2));
        Assert.Equal(50, LimitModel.Even(1000 + LimitModel.FiveHours / 2, 1000, LimitModel.FiveHours));
        Assert.Null(LimitModel.Even(1000, 1000, LimitModel.Week));
        Assert.Null(LimitModel.Boiler(70, null, .2));
    }

    [Fact]
    public void A_failed_poll_keeps_the_last_good_numbers_for_half_an_hour()
    {
        Accept(Row(50, 40, now + 90000, now + 1000));
        Accept(null);
        Assert.Equal((50, 40, null), (Codex.Now.Weekly, Codex.Now.Short, Codex.Age(now))); // One minute is not worth telling.
        now += 600;
        Accept(null);
        Assert.Equal(720, Codex.Age(now));
        Assert.Equal("Данные 12 мин назад", Text().Note);
        now += 400;
        Accept(null);
        Assert.Equal((50, null), (Codex.Now.Weekly, Codex.Now.Short)); // Its reset has passed.
        now += 800;
        Accept(null);
        Assert.Equal((null, ReadingState.Error), (Codex.Now.Weekly, Codex.Now.State));
        Accept(Row(50, 40));
        Accept(new Reading(State: ReadingState.SignIn));
        Assert.Null(Codex.Now.Weekly); // This one is told at once.
    }

    private CardText Text() => CardText.For("", Service.Codex, Codex, now, .2, TimeZoneInfo.Utc);

    [Fact]
    public void The_card_tells_how_long_to_wait_for_the_week()
    {
        now = 1_797_500_040; // Thursday, 2026-12-17 09:34 UTC
        Accept(Row(60, 90, now + 3 * 86400 + 10 * 3600));
        now = 1_797_500_040; // The answer itself has taken a minute.
        Assert.Equal(("3д 10ч", "вс 19:34"), (Text().WeeklyLeft, Text().WeeklyReset));
        now += 3 * 86400;
        Assert.Equal("10ч", Text().WeeklyLeft);
        now += 10 * 3600;
        Assert.Equal(("", "вот-вот"), (Text().WeeklyLeft, Text().WeeklyReset));
        Accept(new Reading(State: ReadingState.SignIn));
        Assert.Equal(("", "--"), (Text().WeeklyLeft, Text().WeeklyReset));
    }

    [Fact]
    public void The_week_is_foretold_only_when_it_does_not_last()
    {
        now = 1_797_500_040 - 60; // Thursday, 2026-12-17 09:34 UTC
        var start = now + 60 - 2 * 86400;
        Accept(Row(60, 90, start + LimitModel.Week));
        // 40% in two days: the other 60% last three days more.
        Assert.Equal(now + 3 * 86400, Codex.WeekEnds(now));
        Assert.Equal(("Лимит недели сработает ~вс 10:00", NoteKind.Caution), (Text().Note, Text().Kind));
        Accept(Row(75, 90, start + LimitModel.Week));
        Assert.Null(Codex.WeekEnds(now));
        Assert.Equal(("", NoteKind.None), (Text().Note, Text().Kind));
        model = new();
        Accept(Row(60, 90, now + 60 + LimitModel.Week - 3600)); // Too early to tell.
        Assert.Null(Codex.WeekEnds(now));
    }

    [Fact]
    public void Five_hours_are_foretold_only_during_work()
    {
        now = 1_797_500_040;
        var reset = now + 3 * 3600;
        Accept(Row(90, 50, null, reset));
        Assert.Null(Codex.ShortEnds(now));
        for (var i = 1; i <= 5; i++) Accept(Row(90, 50 - i, null, reset));
        Assert.Equal(now + 45 * 60, Codex.ShortEnds(now)); // 1% a minute.
        Assert.Equal(("Лимит 5 ч сработает ~10:30", "-1.0%/мин"), (Text().Note, Text().Pace));
        now += 900;
        Assert.Null(Codex.ShortEnds(now));
    }

    [Fact]
    public void The_hint_explains_the_line_and_the_water()
    {
        Accept(Row(10, 100, now + 60 + LimitModel.Week / 2, now + 60 + LimitModel.FiveHours / 4));
        Assert.Equal("Лимит недели: осталось 10%.\nПунктир: при ровном расходе оставалось бы 50%.\nПерерасход 40%: слишком быстро.\n" +
            "Одно деление справа: один полный котёл на 5 часов.", CardText.Hint(Codex, now, true, .2));
        Assert.Equal("Лимит 5 часов: осталось 100%.\nПунктир: при ровном расходе оставалось бы 25%.\nЗапас 75%: можно быстрее.\n" +
            "Воды меньше, чем 100%: недельного лимита хватит только на 50%.", CardText.Hint(Codex, now, false, .2));
        var pasta = CardText.Hint(Codex, now, true, .2, tanks: false, TimeZoneInfo.Utc)!;
        Assert.Matches(@"Черта со стрелками: .*\n.*\nСброс: (вс|пн|вт|ср|чт|пт|сб) \d\d:\d\d\.$", pasta);
        Assert.DoesNotContain("котёл", pasta);
        Assert.Null(CardText.Hint(model[Service.Claude], now, true, .2));
    }

    [Fact]
    public void An_empty_or_useless_boiler_is_told_in_words()
    {
        Accept(Row(60, 0));
        Assert.Equal(("Лимит 5 часов исчерпан", NoteKind.Alarm), (Text().Note, Text().Kind));
        Accept(Row(12, 100));
        Assert.Equal(("Неделя кончится раньше 5 часов", NoteKind.Caution), (Text().Note, Text().Kind));
    }
}

public sealed class HistoryTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("limits-meter-").FullName;
    private string File => Path.Combine(folder, "history.csv");
    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public void The_share_of_the_boiler_is_measured_and_survives_a_restart()
    {
        long now = 1_797_500_000, week = now + 400_000, hours = now + 10_000;
        var history = new History(File, now);
        history.Add(Service.Codex, Row(90, 100), now);
        history.Add(Service.Codex, Row(84, 60), now += 600);
        Assert.Null(history.Share(Service.Codex)); // Too little yet.
        hours += 18_000;
        history.Add(Service.Codex, Row(84, 100), now += 600); // A refill is not a use.
        history.Add(Service.Codex, Row(75, 40), now += 600);
        history.Add(Service.Codex, Row(75, 40), now += 600);
        Assert.Equal(.15, history.Share(Service.Codex)!.Value, 6);
        Assert.Null(history.Share(Service.Claude));
        Assert.Equal(4, System.IO.File.ReadAllLines(File).Length);

        System.IO.File.AppendAllText(File, "half a li\n");
        Assert.Equal(.15, new History(File, now).Share(Service.Codex)!.Value, 6);
        var after = new History(File, now + 40 * 86400);
        Assert.Null(after.Share(Service.Codex)); // The boiler still learns only from recent data.
        Assert.Equal(4, after.Samples(Service.Codex).Count);
        Assert.Equal(5, System.IO.File.ReadAllLines(File).Length); // Loading doesn't rewrite the CSV.

        Reading Row(double weekly, double shorter) => new(weekly, week, shorter, hours, State: ReadingState.Ok);
    }
}

public class MachineTests
{
    [Fact]
    public void The_linkage_fits_the_drawing_at_every_angle()
    {
        for (var i = 0; i <= 100; i++)
        {
            var (x, y, slide, piston) = Machine.Linkage(i * Math.PI / 50);
            Assert.Equal(Machine.Rod, Math.Sqrt(Math.Pow(x - slide, 2) + Math.Pow(y - Machine.WheelY, 2)), 8);
            Assert.Equal(Machine.Crank, Math.Sqrt(Math.Pow(x - Machine.WheelX, 2) + Math.Pow(y - Machine.WheelY, 2)), 8);
            Assert.Equal(Machine.PistonRod, slide - piston, 8);
            // The piston stays in the bore, the crosshead between the gland and the flywheel.
            Assert.InRange(piston, 137 + 2.5, 167 - 2.5);
            Assert.InRange(slide, 173.9 + 4, 207 - 4);
        }
    }

    [Fact]
    public void Each_half_of_the_cylinder_is_squeezed_while_the_piston_moves_into_it()
    {
        for (var i = 1; i < 100; i++)
        {
            var angle = i * Math.PI / 50;
            var moved = Machine.Linkage(angle + .001).Piston - Machine.Linkage(angle - .001).Piston;
            var (right, left) = Machine.Strokes(angle);
            if (i % 50 != 0) Assert.Equal((moved > 0, moved < 0), (right < .5, left < .5));
        }
    }

    [Fact]
    public void Speed_grows_with_the_pace_and_never_looks_backwards()
    {
        Assert.Equal(0, Machine.RpmFor(null));
        Assert.True(Machine.RpmFor(0) >= 10 && Machine.RpmFor(.2) < Machine.RpmFor(1));
        Assert.InRange(Machine.RpmFor(1.0 / 3), 25, 40);
        Assert.InRange(Machine.RpmFor(1.5), 115, 125);
        Assert.True(Machine.RpmFor(10000) * 6 * .03 < 30); // Half of the angle between two spokes.
    }

    [Fact]
    public void It_comes_to_a_complete_rest()
    {
        var machine = new Machine(0, 0) { TargetRpm = 30 };
        for (var i = 0; i < 40; i++) machine.Step(.05);
        Assert.Equal(30, machine.Rpm, 1);
        machine.TargetRpm = 0;
        for (var i = 0; i < 100 && machine.Moving; i++) machine.Step(.05);
        Assert.False(machine.Moving);
        machine.StartRefill(10);
        Assert.True(machine.Moving);
        Assert.Equal(10, machine.Shown(90));
        for (var i = 0; i < 40; i++) machine.Step(.05);
        Assert.Equal(90, machine.Shown(90));
        Assert.False(machine.Moving);
    }
}

public class MeterTests
{
    private long now = 1_797_500_000;
    private readonly Dictionary<Service, Reading> answers = new();
    private readonly Dictionary<Service, long> ages = new();
    private int asked;
    private Meter Create(bool demo = false) => new(demo, () => now, _ => { asked++; return Task.FromResult(new Dictionary<Service, Reading>(answers)); }, () => Task.FromResult(ages));
    private void Answer(Service service, double? weekly, double? shorter, ReadingState state = ReadingState.Ok) => answers[service] = new(weekly, null, shorter, null, State: state);

    [Fact]
    public void The_demo_shows_every_state_and_asks_nobody()
    {
        var meter = Create(demo: true);
        meter.Alert += _ => Assert.Fail("No messages in the demo");
        Assert.Equal(("94%", "12%"), (meter.TextOf(Service.Codex, "").Weekly, meter.TextOf(Service.Claude, "").Short));
        meter.RefreshNow();
        var low = meter.TextOf(Service.Claude, "");
        Assert.Equal(("10%", true, NoteKind.Alarm), (low.Short, low.ShortLow, low.Kind));
        Assert.StartsWith("Лимит 5 ч сработает ~", low.Note);
        for (var i = 0; i < 5; i++) meter.RefreshNow();
        var blocked = meter.TextOf(Service.Claude, "");
        Assert.Equal(("42%", "↑ неделя", "Лимит недели исчерпан"), (blocked.Short, blocked.ShortReset, blocked.Note));
        Assert.StartsWith("Пример 7 из 11", meter.Footer);
        for (var i = 0; i < 3; i++) meter.RefreshNow();
        Assert.Equal(("Данные 12 мин назад", true), (meter.TextOf(Service.Claude, "").Note, meter.TextOf(Service.Claude, "").Faded));
        Assert.Equal("Лимит 5 часов исчерпан", meter.TextOf(Service.Codex, "").Note);
        meter.RefreshNow();
        Assert.Equal("Codex: нет данных", meter.TextOf(Service.Codex, "").Note);
        Assert.Equal("Claude: войдите, нажмите здесь", meter.TextOf(Service.Claude, "").Note);
        meter.RefreshNow();
        meter.Tick();
        Assert.StartsWith("Пример 1 из 11", meter.Footer);
        Assert.Equal(0, asked);
    }

    [Fact]
    public void It_asks_tells_once_and_waits()
    {
        var meter = Create();
        var told = new List<string>();
        meter.Alert += told.Add;
        Assert.Equal(("--", "", NoteKind.None), (meter.TextOf(Service.Codex, "").Weekly, meter.TextOf(Service.Codex, "").Note, meter.TextOf(Service.Codex, "").Kind));
        Answer(Service.Codex, 10, 7.5);
        Answer(Service.Claude, null, null, ReadingState.SignIn);
        meter.Tick();
        meter.Tick();
        Assert.Equal(1, asked);
        Assert.Equal("Codex: лимит недели на исходе, осталось 10%\nCodex: лимит 5 часов на исходе, осталось 7.5%", Assert.Single(told));
        Assert.Equal("Claude: войдите, нажмите здесь", meter.TextOf(Service.Claude, "").Note);
        Assert.Equal("--", meter.TextOf(Service.Claude, "").Weekly);
        now += 60;
        meter.Tick();
        Assert.Equal(2, asked);
        Assert.Single(told);
    }

    [Fact]
    public void At_rest_only_the_water_moves_and_on_pause_nothing_does()
    {
        var meter = Create();
        Answer(Service.Codex, 55, 40);
        Answer(Service.Claude, 50, 70);
        meter.Tick();
        Assert.False(meter.Moving);
        var (angle, wave) = (meter.MachineOf(Service.Codex).Angle, meter.MachineOf(Service.Codex).Wave);
        meter.Frame(.1);
        Assert.Equal(angle, meter.MachineOf(Service.Codex).Angle);
        Assert.True(meter.MachineOf(Service.Codex).Wave > wave);
        ages[Service.Codex] = 3;
        now += 30;
        meter.Tick();
        Assert.True(meter.Moving);
        meter.Pause(true);
        Assert.False(meter.Moving || meter.Alive(Service.Codex) || meter.Alive(Service.Claude));
        Assert.EndsWith("пауза", meter.Footer);
        meter.Pause(false);
        ages.Clear();
        now += 400;
        meter.Tick();
        for (var i = 0; i < 100; i++) meter.Frame(.05);
        Assert.False(meter.Moving);
    }

    [Theory]
    [InlineData(50.0, 40.0, true)]
    [InlineData(50.0, 0.0, true)]
    [InlineData(0.0, 40.0, false)] // Nothing for the week: the boiler is shown empty too.
    [InlineData(null, null, false)]
    public void An_empty_machine_does_not_move_at_all(double? weekly, double? shorter, bool alive)
    {
        var meter = Create();
        Answer(Service.Codex, weekly, shorter);
        meter.Tick();
        for (var i = 0; i < 30; i++) meter.Frame(.05); // The red light of a low quota fades first.
        Assert.Equal(alive, meter.Alive(Service.Codex));
    }

    [Fact]
    public void Work_that_has_just_started_is_asked_about_soon()
    {
        var meter = Create();
        Answer(Service.Codex, 55, 40);
        for (var i = 0; i < 40; i++, now += 60) meter.Tick();
        var before = asked;
        now += 30;
        ages[Service.Codex] = 1;
        meter.Tick();
        now += 1;
        meter.Tick();
        Assert.Equal(before + 1, asked);
    }
}
