namespace OpenG27FFB.Core;

/// <summary>
/// The full set of user-tunable settings for a G27: axis calibration plus
/// rotation range, master FFB gain and steering deadzone. Persisted via
/// <see cref="ConfigStore"/>. All properties are mutable (rather than a
/// record) so the App layer can update individual fields in place (e.g. a
/// single calibration capture) and so <see cref="System.Text.Json"/> can
/// deserialize it without a matching constructor.
/// </summary>
public sealed class DeviceConfig
{
    public AxisCalibration Steering { get; set; } = AxisCalibration.Default;
    public PedalCalibration Throttle { get; set; } = PedalCalibration.Default;
    public PedalCalibration Brake { get; set; } = PedalCalibration.Default;
    public PedalCalibration Clutch { get; set; } = PedalCalibration.Default;

    /// <summary>
    /// Maps each game-role pedal (Throttle/Brake/Clutch) to the physical
    /// report byte it reads from, so a user can correct a wrong pedal
    /// assignment themselves. Missing from older config JSON deserializes to
    /// a fresh <see cref="PedalRoleMapping"/> (its hardware-confirmed
    /// defaults), since System.Text.Json only overwrites properties that are
    /// actually present in the JSON.
    /// </summary>
    public PedalRoleMapping PedalRoles { get; set; } = new();

    /// <summary>Wheel rotation range in degrees, applied via <see cref="Lg4ffReports.SetRange"/>.</summary>
    public int RotationDeg { get; set; } = 900;

    /// <summary>
    /// OPT-IN: when true (and telemetry is fresh and the wheel is connected),
    /// the wheel's rotation range auto-matches the current car via WF2's
    /// <c>steeringWheelLockToLock</c> telemetry, overriding the manual
    /// <see cref="RotationDeg"/> while active (the manual value is preserved
    /// and restored when the feature is off or telemetry goes stale). DEFAULT
    /// false for back-compat: missing from older config JSON deserializes to
    /// <c>false</c>.
    /// </summary>
    public bool AutoRangeFromGame { get; set; } = false;

    /// <summary>Overall force-feedback output multiplier, 1.0 = 100%.</summary>
    public double MasterGain { get; set; } = 1.0;

    /// <summary>Half-width, in normalized units (0..1), of the steering deadzone around center.</summary>
    public double Deadzone { get; set; } = 0.02;

    /// <summary>
    /// Persistent autocenter (spring) strength, 0..100%. 0 disables autocenter
    /// entirely — useful for sim games that provide their own force feedback.
    /// Missing from older config JSON deserializes to 0 (default).
    /// </summary>
    public int AutocenterStrength { get; set; } = 0;

    /// <summary>
    /// Persistent damper strength, 0..100%. 0 disables the damper effect —
    /// useful for sim games that provide their own force feedback. Missing
    /// from older config JSON deserializes to 0 (default).
    /// </summary>
    public int DamperStrength { get; set; } = 0;

    /// <summary>
    /// When true, the app attempts to connect the G27 automatically on
    /// startup so per-game profile detection can apply settings hands-off.
    /// Missing from older config JSON deserializes to <c>true</c> (the
    /// property initializer default), since System.Text.Json only overwrites
    /// properties that are actually present in the JSON.
    /// </summary>
    public bool AutoConnectOnStartup { get; set; } = true;

    /// <summary>
    /// Persistent friction strength, 0..100%, applied via
    /// <see cref="Lg4ffReports.Friction"/>. 0 disables the friction effect —
    /// useful for sim games that provide their own force feedback. Missing
    /// from older config JSON deserializes to 0 (default).
    /// </summary>
    public int FrictionStrength { get; set; } = 0;

    /// <summary>
    /// Manual RPM/shift-LED bar test value, 0..100%, applied via
    /// <see cref="Lg4ffReports.SetLeds"/> and <see cref="Lg4ffReports.LedBarForPercent"/>.
    /// Nothing currently feeds live RPM telemetry into this — there's no
    /// in-game data source wired up yet — so it exists purely as a manual
    /// test/verification control for the Settings tab. Missing from older
    /// config JSON deserializes to 0 (default, all LEDs off).
    /// </summary>
    public int RpmLedPercent { get; set; } = 0;

    /// <summary>
    /// What drives the rev-LED bar. <see cref="RpmLedSource.Manual"/> (default)
    /// uses <see cref="RpmLedPercent"/>; an axis source maps that input's live
    /// normalized value onto the LEDs every UI tick, so the bar works as e.g. a
    /// throttle meter in games that don't control the LEDs. Missing from older
    /// config JSON deserializes to <see cref="RpmLedSource.Manual"/>.
    /// </summary>
    public RpmLedSource RpmLedSource { get; set; } = RpmLedSource.Manual;

    // ---- Wreckfest 2 UDP telemetry -----------------------------------------

    /// <summary>
    /// When true, the app listens for Wreckfest 2 "Pino" UDP telemetry so the
    /// rev-LEDs (via <see cref="OpenG27FFB.Core.RpmLedSource.GameTelemetry"/>)
    /// and the opt-in Game-FFB path can use live game data. Missing from older
    /// config JSON deserializes to <c>true</c> (the property initializer
    /// default), since System.Text.Json only overwrites properties present in
    /// the JSON.
    /// </summary>
    public bool TelemetryEnabled { get; set; } = true;

    /// <summary>
    /// UDP port the telemetry listener binds on loopback. Must match WF2's
    /// savegame telemetry config.json (udp port, default 23123). Missing from
    /// older config JSON deserializes to
    /// <see cref="TelemetryListener.DefaultPort"/>.
    /// </summary>
    public int TelemetryPort { get; set; } = TelemetryListener.DefaultPort;

    /// <summary>
    /// OPT-IN: when true (and telemetry is running and the wheel is connected),
    /// the game's own force (InputExtended.ffbForce) is streamed to the wheel
    /// as constant force — real collision/gravel/steering feel. DEFAULT false
    /// for safety: the user opts in and tests carefully. Missing from older
    /// config JSON deserializes to <c>false</c>.
    /// </summary>
    public bool GameFfbEnabled { get; set; } = false;

    /// <summary>
    /// Game-FFB strength as a percentage (0..150, default 100) applied on top
    /// of <see cref="MasterGain"/> when scaling <c>ffbForce</c> to the
    /// constant-force byte. Missing from older config JSON deserializes to 100
    /// (the property initializer default), since System.Text.Json only
    /// overwrites properties present in the JSON.
    /// </summary>
    public int GameFfbGain { get; set; } = 100;

    /// <summary>
    /// Flips the sign of the streamed game force. The game's ffbForce sign
    /// convention may not match the G27's constant-force direction on real
    /// hardware, so this lets the user correct it without a rebuild. Missing
    /// from older config JSON deserializes to <c>false</c>.
    /// </summary>
    public bool GameFfbInvert { get; set; } = false;
}
