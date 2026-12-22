namespace LimitsMeter.Core;

/// <summary>One wheel between two steam engines. The one that has no work lets the wheel go and stands still.</summary>
public sealed class Twin
{
    private const double Hitching = .7;
    private readonly double[] held = [1, 1];
    private readonly bool[] works = [true, true];

    public Machine Wheel { get; } = new(1.2, 1);
    public bool Moving => Wheel.Moving || Enumerable.Range(0, 2).Any(side => held[side] != Goal(side));

    /// <summary>1 when the rod of this engine is on the wheel, 0 when it hangs down.</summary>
    public double Held(bool other) => held[other ? 1 : 0] is var part ? part * part * (3 - 2 * part) : 0;

    /// <summary>Both together turn it faster than each of them alone.</summary>
    /// <param name="own">Pace of the first engine; null when it does not work.</param>
    public void Aim(double? own, double? other)
    {
        Wheel.TargetRpm = own == null && other == null ? 0 : Machine.RpmFor((own ?? 0) + (other ?? 0));
        if (own != null || other != null) (works[0], works[1]) = (own != null, other != null); // At rest everything stays as it is.
    }

    public void Settle()
    {
        Wheel.Settle();
        for (var side = 0; side < 2; side++) held[side] = Goal(side);
    }

    public void Step(double seconds)
    {
        Wheel.Step(seconds);
        for (var side = 0; side < 2; side++)
            held[side] = works[side] ? Math.Min(1, held[side] + seconds / Hitching) : Math.Max(0, held[side] - seconds / Hitching);
    }

    private double Goal(int side) => works[side] ? 1 : 0;
}
