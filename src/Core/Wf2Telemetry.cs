namespace OpenG27.Core;

/// <summary>
/// The subset of Wreckfest 2 "Pino" UDP telemetry this app consumes, decoded
/// from a single Main packet by <see cref="PinoTelemetry.TryParseMain"/>.
/// Engine RPM drives the rev-LED bar; <see cref="FfbForce"/> is the game's own
/// normalized (signed, -1..+1) force that the opt-in Game-FFB path streams to
/// the wheel as constant force.
/// </summary>
public readonly struct Wf2Telemetry
{
    public Wf2Telemetry(int rpm, int rpmMax, int rpmRedline, int rpmIdle, float ffbForce, bool ffbEnabled, int steeringLockToLock, ushort playerStatusFlags)
    {
        Rpm = rpm;
        RpmMax = rpmMax;
        RpmRedline = rpmRedline;
        RpmIdle = rpmIdle;
        FfbForce = ffbForce;
        FfbEnabled = ffbEnabled;
        SteeringLockToLock = steeringLockToLock;
        PlayerStatusFlags = playerStatusFlags;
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

    /// <summary>
    /// Player status bitfield (Main packet U16 at byte offset 1090). Bits:
    /// IN_RACE=1&lt;&lt;0, CAR_DRIVABLE=1&lt;&lt;1, PHYSICS_RUNNING=1&lt;&lt;2,
    /// CONTROL_PLAYER=1&lt;&lt;3, CONTROL_AI=1&lt;&lt;4. Used to gate Game-FFB so the
    /// wheel goes quiet when the AI takes over the car (e.g. post-race
    /// leaderboard) instead of being driven off-center by phantom force.
    /// </summary>
    public ushort PlayerStatusFlags { get; }

    /// <summary>IN_RACE flag (bit 0).</summary>
    public bool InRace => (PlayerStatusFlags & (1 << 0)) != 0;

    /// <summary>PHYSICS_RUNNING flag (bit 2).</summary>
    public bool PhysicsRunning => (PlayerStatusFlags & (1 << 2)) != 0;

    /// <summary>CONTROL_PLAYER flag (bit 3) — the human is driving the car.</summary>
    public bool PlayerInControl => (PlayerStatusFlags & (1 << 3)) != 0;

    /// <summary>CONTROL_AI flag (bit 4) — the AI is driving the car.</summary>
    public bool AiInControl => (PlayerStatusFlags & (1 << 4)) != 0;
}
