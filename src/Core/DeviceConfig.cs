namespace OpenG27.Core;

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
    /// The GLOBAL (non-telemetry) driver of the rev-LED bar.
    /// <see cref="RpmLedSource.Manual"/> (default) uses <see cref="RpmLedPercent"/>;
    /// an axis source maps that input's live normalized value onto the LEDs
    /// every UI tick, so the bar works as e.g. a throttle meter in games that
    /// don't control the LEDs. Driving the LEDs from real engine RPM is now a
    /// per-game-profile setting (<see cref="GameProfile.LedsFromTelemetryRpm"/>),
    /// which overrides this only while its game is active. Missing from older
    /// config JSON deserializes to <see cref="RpmLedSource.Manual"/>.
    /// </summary>
    public RpmLedSource RpmLedSource { get; set; } = RpmLedSource.Manual;

    /// <summary>
    /// Duration, in milliseconds, that each on/off phase of the rev/shift-LED
    /// blink is shown when a LED source reaches 100% (full throttle/brake/clutch,
    /// full steering lock, the manual slider at 100%, or the telemetry RPM
    /// redline). A full on+off cycle is twice this value, so ~100 ms ≈ 5
    /// blinks/sec. Sensible range 30..1000. Missing from older config JSON
    /// deserializes to 100 (the property initializer default), since
    /// System.Text.Json only overwrites properties actually present in the JSON.
    /// </summary>
    public int LedBlinkIntervalMs { get; set; } = 100;

    // NOTE: Wreckfest 2 UDP telemetry, Game-FFB and auto-range settings used to
    // live here as global settings. They are now per-game-profile (see
    // GameProfile), because they are game-specific — only games that emit WF2
    // "Pino" telemetry can use them. Older config JSON that still contains the
    // removed TelemetryEnabled/TelemetryPort/GameFfbEnabled/GameFfbGain/
    // GameFfbInvert/AutoRangeFromGame properties still loads fine: System.Text.Json
    // ignores unknown properties by default.
}
