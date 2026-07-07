namespace OpenG27FFB.Core;

/// <summary>
/// The subset of Wreckfest 2 "Pino" UDP telemetry this app consumes, decoded
/// from a single Main packet by <see cref="PinoTelemetry.TryParseMain"/>.
/// Engine RPM drives the rev-LED bar; <see cref="FfbForce"/> is the game's own
/// normalized (signed, -1..+1) force that the opt-in Game-FFB path streams to
/// the wheel as constant force.
/// </summary>
public readonly struct Wf2Telemetry
{
    public Wf2Telemetry(int rpm, int rpmMax, int rpmRedline, int rpmIdle, float ffbForce, bool ffbEnabled, int steeringLockToLock)
    {
        Rpm = rpm;
        RpmMax = rpmMax;
        RpmRedline = rpmRedline;
        RpmIdle = rpmIdle;
        FfbForce = ffbForce;
        FfbEnabled = ffbEnabled;
        SteeringLockToLock = steeringLockToLock;
    }

    /// <summary>Current engine RPM.</summary>
    public int Rpm { get; }

    /// <summary>Limiter RPM (Car::Engine.rpmMax).</summary>
    public int RpmMax { get; }

    /// <summary>Upshift/redline RPM (Car::Engine.rpmRedline).</summary>
    public int RpmRedline { get; }

    /// <summary>Idle RPM (Car::Engine.rpmIdle).</summary>
    public int RpmIdle { get; }

    /// <summary>
    /// Game-produced force feedback, normalized and SIGNED (roughly -1..+1;
    /// InputExtended.ffbForce). Positive/negative is the game's own sign
    /// convention — the App exposes an invert toggle since it may not match
    /// the G27's constant-force sign on real hardware.
    /// </summary>
    public float FfbForce { get; }

    /// <summary>
    /// The game's INPUT_FLAGS_FFB_ENABLED bit. Per the Pino header this is
    /// "informative, not to be used as a physics-running flag" — surfaced for
    /// the status readout only, not used to gate output.
    /// </summary>
    public bool FfbEnabled { get; }

    /// <summary>
    /// The current car's steering wheel lock-to-lock rotation in degrees
    /// (Car::Chassis.steeringWheelLockToLock). Used by the App's opt-in
    /// auto-range feature to match the wheel's physical rotation range to
    /// whatever car the player is driving. 0 when no car is loaded.
    /// </summary>
    public int SteeringLockToLock { get; }
}
