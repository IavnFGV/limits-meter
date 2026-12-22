namespace LimitsMeter.Core.Pasta;

/// <summary>
/// One eater with two bowls: his own limits on the left, those of other companies' models on the right.
/// From the left he eats as he is, head down. For the right he puts on a mask and turns over, to look like everybody else. The two masks take turns: which model works is not known.
/// </summary>
public sealed class Juggler
{
    /// <summary>Bites from one bowl when both are being spent, and bites in one mask.</summary>
    private const int Turn = 3, Masked = 4;
    private const double Dressing = .8, Turning = .5;
    private bool wanted, worn, swaps;
    private double on, turn;
    private int since;

    public Director Own { get; } = new();
    public Director Other { get; } = new();

    public double? Period(Portion own, Portion other) =>
        Moves ? 1 / 12.0 : (Own.Period(own), Other.Period(other)) is var (a, b) && a != null && b != null ? Math.Min(a.Value, b.Value) : a ?? b;

    private double Goal => wanted && !swaps ? 1 : 0;
    private bool Moves => on != Goal || turn != (wanted ? 1 : 0);

    public void Settle(Portion own, Portion other)
    {
        Own.Settle(own);
        Other.Settle(other);
        wanted = !Own.Plays(own) && Other.Plays(other);
        on = turn = wanted ? 1 : 0;
        (swaps, since) = (false, 0);
    }

    public void Step(double seconds, Portion own, Portion other)
    {
        var (ready, bites) = (!Moves, Own.Bites + Other.Bites);
        Own.Step(seconds, own, ready && !wanted);
        Other.Step(seconds, other, ready && wanted);
        if (!ready)
        {
            // First the mask, then over; on the way back the other way round. The masks are changed sitting.
            if (!wanted && turn > 0) turn = Math.Max(0, turn - seconds / Turning);
            else if (wanted && !swaps && on == 1) turn = Math.Min(1, turn + seconds / Turning);
            else on = Goal > on ? Math.Min(1, on + seconds / Dressing) : Math.Max(0, on - seconds / Dressing);
            if (on == 0 && swaps) (swaps, worn) = (false, !worn);
            return;
        }
        var bitten = Own.Bites + Other.Bites > bites;
        if (bitten) since++;
        var (left, right) = (Own.Plays(own), Other.Plays(other));
        if (!bitten && (wanted ? right : left)) return; // Never in the middle of a bite.
        var next = left && right ? since >= Turn ? !wanted : wanted : right;
        if (next != wanted)
        {
            if (!next) worn = !worn; // Next time the other mask.
            (wanted, since) = (next, 0);
        }
        else if (wanted && !left && since >= Masked) (swaps, since) = (true, 0);
    }

    /// <summary>The film and what happens at each of the bowls.</summary>
    public (Frame Film, Frame Left, Frame Right) Frames(Portion own, Portion other, CostumeInfo costume, string eater, string first, string second)
    {
        var (left, right) = (Own.Frame(own, costume, eater, true), Other.Frame(other, costume, eater, false));
        var (ready, a, b) = (!Moves, Rules.StateOf(own), Rules.StateOf(other));
        var film = wanted ? right : left;
        var both = a == State.WeekOver && b == State.WeekOver;
        if (Glad(left)) film = left;
        else if (Glad(right)) film = right;
        else if (both) film = right.Event != null ? right : left;
        else if (!ready || film.Pose is not (Pose.Eats or Pose.Frozen or Pose.Bars)) // Nobody eats, but one empty bowl is no reason to leave.
            film = film with { Pose = Out(a) && Out(b) ? Pose.Waits : Pose.Idle, Event = null, Camera = Camera.Wide, Glitches = [], Part = 0 };
        film = film with { UpsideDown = turn < 1, Guise = new(first, second, worn, on, turn, wanted && ready), Camera = film.Camera == Camera.Mirrored ? Camera.Middle : film.Camera };
        return (film, At(left, ready && !wanted), At(right, ready && wanted));

        static bool Glad(Frame frame) => frame.Event is Happening.RefillShort or Happening.RefillWeek;
        static bool Out(State state) => state is State.WeekOver or State.ShortOver;
        static Frame At(Frame frame, bool acts) => acts || frame.Pose != Pose.Eats ? frame : frame with { Pose = Pose.Idle, Part = 0, Glitches = [] };
    }
}
