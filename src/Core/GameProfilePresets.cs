namespace OpenG27FFB.Core;

/// <summary>
/// Built-in, ready-to-use <see cref="GameProfile"/> presets the user can add
/// with one click from the Profiles tab. Each preset is complete and works
/// out-of-the-box (correct process match, rotation, and telemetry format/tunables).
/// </summary>
public static class GameProfilePresets
{
    /// <summary>
    /// Wreckfest 2 preset: 900° rotation, Pino UDP telemetry with Game-FFB,
    /// telemetry auto-range and RPM-driven LEDs all enabled. The user's WF2 exe
    /// is <c>Wreckfest2.exe</c>, so the process name is <c>Wreckfest2</c>.
    /// </summary>
    public static GameProfile Wreckfest2 { get; } = new(
        Name: "Wreckfest 2",
        ProcessMatch: "Wreckfest2",
        RotationDeg: 900,
        AutocenterStrength: 0,
        DamperStrength: 0,
        TelemetryFormat: TelemetryFormat.WreckfestPino,
        GameFfbEnabled: true,
        GameFfbGain: 100,
        GameFfbInvert: true, // WF2's ffbForce sign is opposite the G27 constant-force direction; verified on hardware.
        AutoRangeFromGame: true,
        LedsFromTelemetryRpm: true);

    /// <summary>All built-in presets, in menu order.</summary>
    public static IReadOnlyList<GameProfile> All { get; } = new[] { Wreckfest2 };
}
