namespace LimitsMeter.Core;

/// <summary>Motion of one steam engine. Knows nothing about drawing.</summary>
public sealed class Machine(double angle, double wave)
{
    public const double WheelX = 245, WheelY = 128, Crank = 12, Rod = 55, PistonRod = 38; // Units of the card.
    public const double RefillSeconds = 1.65, FlashSeconds = 1.1, RestWave = 1;
    private double shownRpm;
    private double? refillFrom, refillAge, weeklyFlash, shortFlash;

    public double Angle { get; private set; } = angle;
    public double Wave { get; private set; } = wave;
    public double Phase { get; private set; }
    public double Rpm => shownRpm;
    public double TargetRpm { get; set; }
    public bool Refilling => refillAge != null;
    /// <summary>0 to 1; 1 when there is no refill.</summary>
    public double Refill => refillAge is { } age ? Math.Min(1, age / RefillSeconds) : 1;
    /// <summary>The mechanism itself is busy; the water moves on its own.</summary>
    public bool Moving => shownRpm > 0 || TargetRpm > 0 || Refilling || weeklyFlash != null || shortFlash != null;

    /// <summary>
    /// Turning at all means "working now"; the speed shows the pace. An even use of the 5-hour quota, 0.33% per minute,
    /// is about 34 rpm, while 1.5% per minute is about 120 rpm. At 30 ms per frame even the fastest turn
    /// moves by less than 26 degrees per frame, below half the gap between spokes.
    /// </summary>
    public static double RpmFor(double? pace) => pace is { } value ? 12 + 128 * (1 - Math.Exp(-Math.Pow(value, 1.5))) : 0;

    /// <summary>Crank pin, crosshead and piston for an angle. The cylinder axis passes through the wheel centre.</summary>
    public static (double PinX, double PinY, double Slide, double Piston) Linkage(double angle)
    {
        var (x, y) = (WheelX + Crank * Math.Cos(angle), WheelY + Crank * Math.Sin(angle));
        var slide = x - Math.Sqrt(Rod * Rod - (y - WheelY) * (y - WheelY));
        return (x, y, slide, slide - PistonRod);
    }

    /// <summary>
    /// Part of the turn since the piston began to squeeze each half of the cylinder: up to .5 it squeezes,
    /// then the steam is let out. Right: while the piston goes to the wheel. Left: half a turn later.
    /// </summary>
    public static (double Right, double Left) Strokes(double angle)
    {
        var left = angle / (2 * Math.PI);
        left -= Math.Floor(left);
        return ((left + .5) % 1, left);
    }

    public void StartRefill(double from) => (refillFrom, refillAge) = (from, 0);
    public void Flash(bool weekly)
    {
        if (weekly) weeklyFlash = 0;
        else shortFlash = 0;
    }

    /// <summary>Extra strength of the red light right after an alert, 1 to 0.</summary>
    public double FlashOf(bool weekly) => (weekly ? weeklyFlash : shortFlash) is { } age ? 1 - age / FlashSeconds : 0;

    /// <summary>Ends what would otherwise stay half done while the picture stands still.</summary>
    public void Settle() => (refillFrom, refillAge, weeklyFlash, shortFlash) = (null, null, null, null);

    /// <summary>The short value to draw: rises smoothly during a refill.</summary>
    public double? Shown(double? value)
    {
        if (value is not { } target || refillFrom is not { } from) return value;
        var part = Math.Clamp((Refill - .25) / .45, 0, 1);
        return from + (target - from) * part * part * (3 - 2 * part);
    }

    public void Step(double seconds)
    {
        Phase += seconds;
        if (refillAge is { } age && (refillAge = age + seconds) >= RefillSeconds) (refillFrom, refillAge) = (null, null);
        if (weeklyFlash is { } weekly && (weeklyFlash = weekly + seconds) >= FlashSeconds) weeklyFlash = null;
        if (shortFlash is { } shorter && (shortFlash = shorter + seconds) >= FlashSeconds) shortFlash = null;
        shownRpm += (TargetRpm - shownRpm) * (1 - Math.Exp(-5 * seconds));
        if (Math.Abs(shownRpm - TargetRpm) < .035) shownRpm = TargetRpm;
        // The water is never quite still; with the machine at rest it only sways.
        var work = Refilling ? 1 : Math.Min(1, shownRpm / 12);
        Wave += seconds * (RestWave + (1.6 - RestWave) * work + Math.Min(shownRpm, 60) * .09);
        Angle = (Angle + shownRpm * seconds * Math.PI / 30) % (2 * Math.PI);
    }
}
