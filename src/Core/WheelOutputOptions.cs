namespace OpenG27FFB.Core;

/// <summary>
/// Safety and behavior tuning for <see cref="WheelOutput"/>.
/// </summary>
/// <param name="MaxSlewPerTick">Maximum per-call change in normalized force ([-1,1] scale) allowed by the slew-rate limiter.</param>
/// <param name="WatchdogMs">If no <see cref="WheelOutput.SetForce"/> call arrives within this many milliseconds, force is driven to center.</param>
/// <param name="DefaultRangeDeg">Rotation range (degrees) applied by <see cref="WheelOutput.Init"/>.</param>
public sealed record WheelOutputOptions(
    double MaxSlewPerTick,
    int WatchdogMs,
    int DefaultRangeDeg = 900);
