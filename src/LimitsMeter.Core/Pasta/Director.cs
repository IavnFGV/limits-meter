namespace LimitsMeter.Core.Pasta;

/// <summary>Everything needed to draw one picture.</summary>
/// <param name="Part">How far the shot or the event is, 0 to 1.</param>
/// <param name="Time">Seconds since the beginning, for breathing, blinking and grain.</param>
public sealed record Frame(State State, Pose Pose, Happening? Event, double Part, double Time, Tool Tool, Camera Camera, Glitch[] Glitches,
    double Pasta, double Sauce, Costume Costume, string Eater, bool UpsideDown)
{
    /// <summary>Two bowls, a hand for each of them, and masks for the second one.</summary>
    public Guise? Guise { get; init; }

    public bool Has(Glitch glitch) => Array.IndexOf(Glitches, glitch) >= 0;
}

/// <summary>The masks of the eater who has two bowls.</summary>
/// <param name="Worn">Which of the two is on the face or on the way to it.</param>
/// <param name="On">0 hangs aside, 1 is on the face.</param>
/// <param name="Turn">0 hangs head down, 1 sits like everybody else; between them he turns over.</param>
/// <param name="Right">Eats with the other hand, from the right bowl.</param>
public sealed record Guise(string First, string Second, bool Worn, double On, double Turn, bool Right)
{
    public string Mask => Worn ? Second : First;
}

/// <summary>Leads one card: which shot is on, what has just happened and which numbers to show between the polls.</summary>
public sealed class Director
{
    private int shot;
    private double part, time, eventPart;
    private Happening? happening;
    private State? state;
    private bool played;

    /// <summary>The numbers on the screen; they run down smoothly.</summary>
    public double? Week { get; private set; }
    public double? Short { get; private set; }
    /// <summary>How many bites have been finished.</summary>
    public int Bites { get; private set; }
    public Happening? Event => happening;
    public bool Plays(Portion data) => Rules.Phrases(Rules.StateOf(data)) != null && !played;

    /// <summary>Seconds between two pictures; null when the picture stands still.</summary>
    public double? Period(Portion data) => Rules.StateOf(data) switch
    {
        State.NoData or State.Stale => null,
        var now when happening != null || Rules.Phrases(now) != null && !(now == State.ShortOver && played) => 1 / 12.0,
        _ => 1 / 6.0,
    };

    /// <summary>Takes the numbers as they are, for a pause and for the first picture.</summary>
    public void Settle(Portion data)
    {
        (Week, Short, happening) = (data.Week, data.Short, null);
        Enter(Rules.StateOf(data), quiet: true);
    }

    /// <param name="acts">False: only the numbers go on, he is busy with the other bowl.</param>
    public void Step(double seconds, Portion data, bool acts = true)
    {
        var now = Rules.StateOf(data);
        if (state == null) Settle(data);
        Enter(now, quiet: false);
        if (now is State.NoData or State.Stale) // The picture is as old as the numbers.
        {
            (Week, Short, happening) = (data.Week, data.Short, null);
            return;
        }
        // A rise by some percent is a reset; the week comes first, it is rarer.
        if (data.Week > Week + 2) Begin(Happening.RefillWeek);
        else if (data.Short > Short + 2 && data.Week is not <= 0 && happening != Happening.RefillWeek) // No joy without pasta.
            Begin(Happening.RefillShort);
        var pace = data.Pace ?? 0;
        Week = data.Week is { } week ? Rules.Glide(Week ?? week, week, pace * data.Share, seconds) : null;
        Short = data.Short is { } shorter ? Rules.Glide(Short ?? shorter, shorter, pace, seconds) : null;

        time += seconds;
        if (happening is { } current)
        {
            eventPart += seconds / (current switch { Happening.RefillShort => 2.4, Happening.RefillWeek => 3, _ => 4 });
            if (eventPart >= 1) happening = null;
            return;
        }
        if (!acts || Rules.Phrases(now) is not { } phrases || played) return;
        part += seconds / (now == State.ShortOver ? Script.Tempos[0] : Rules.TempoOf(data.Pace)).Seconds;
        if (part < 1) return;
        (part, shot, Bites) = (0, shot + 1, Bites + 1);
        played = now == State.ShortOver && shot >= phrases.Sum(phrase => phrase.Length);
    }

    public Frame Frame(Portion data, CostumeInfo costume, string eater, bool upsideDown)
    {
        var now = Rules.StateOf(data);
        var (pasta, sauce) = Rules.Plate(data);
        var calm = new Frame(now, Pose.Idle, null, 0, time, Tool.Fork, Camera.Wide, [], pasta, sauce, costume.Id, eater, upsideDown);
        if (now == State.NoData) return calm with { Pose = Pose.Bars };
        if (now == State.Stale) return calm with { Pose = Pose.Frozen, Part = .52, Camera = Camera.Middle };
        if (happening is { } current)
            return calm with { Event = current, Part = eventPart, Pose = current == Happening.Unmask ? Pose.Unmasks : Pose.Cheers };
        if (Rules.Phrases(now) is { } phrases && !played)
        {
            var (what, opening) = Rules.ShotOf(phrases, shot, costume);
            var tempo = now == State.ShortOver ? Script.Tempos[0] : Rules.TempoOf(data.Pace);
            return calm with
            {
                Pose = Pose.Eats, Part = part, Tool = what.Tool, Camera = what.Camera,
                Glitches = opening ? [] : Rules.GlitchesOf(shot, tempo.Glitches),
            };
        }
        return calm with
        {
            Pose = now switch { State.WeekOver => Pose.Gone, State.ShortOver => Pose.Waits, _ => Pose.Idle },
            Camera = now == State.Idle ? Camera.Wide : Camera.Middle,
        };
    }

    private void Enter(State next, bool quiet)
    {
        if (state == next) return;
        var was = state;
        (state, shot, part) = (next, 0, 0);
        played = quiet; // After a start there is no need to play what has happened long ago.
        if (next != State.ShortOver) played = false;
        if (next == State.WeekOver && was != null && was != State.NoData && !quiet) Begin(Happening.Unmask);
    }

    private void Begin(Happening value)
    {
        if (happening == value) return;
        (happening, eventPart) = (value, 0);
    }
}
