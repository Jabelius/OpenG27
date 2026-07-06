using System;

namespace OpenG27FFB.Core;

/// <summary>
/// Safety and behavior tuning for <see cref="WheelOutput"/>.
/// </summary>
/// <param name="MaxSlewPerTick">Maximum per-call change in normalized force ([-1,1] scale) allowed by the slew-rate limiter.</param>
/// <param name="WatchdogMs">If no <see cref="WheelOutput.SetForce"/> call arrives within this many milliseconds, force is driven to center.</param>
/// <param name="DefaultRangeDeg">Rotation range (degrees) applied by <see cref="WheelOutput.Init"/>.</param>
/// <exception cref="ArgumentOutOfRangeException">
/// Thrown if <paramref name="MaxSlewPerTick"/> or <paramref name="WatchdogMs"/> is not
/// strictly positive. Both values gate safety-critical behavior (the slew-rate limiter
/// and the watchdog fail-safe); non-positive values would either freeze the output at
/// whatever force it last held, invert the clamp bounds, or disable the watchdog outright.
/// </exception>
public sealed record WheelOutputOptions
{
    public double MaxSlewPerTick { get; }
    public int WatchdogMs { get; }
    public int DefaultRangeDeg { get; }

    public WheelOutputOptions(double MaxSlewPerTick, int WatchdogMs, int DefaultRangeDeg = 900)
    {
        if (MaxSlewPerTick <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxSlewPerTick), MaxSlewPerTick, "MaxSlewPerTick must be strictly positive.");
        }

        if (WatchdogMs <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(WatchdogMs), WatchdogMs, "WatchdogMs must be strictly positive.");
        }

        this.MaxSlewPerTick = MaxSlewPerTick;
        this.WatchdogMs = WatchdogMs;
        this.DefaultRangeDeg = DefaultRangeDeg;
    }
}
