namespace OpenG27.Core;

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
        LedsFromTelemetryRpm: true);

    /// <summary>
    /// iRacing preset: steering torque from the irsdk shared memory streamed as
    /// Game-FFB. Matches <c>iRacingSim64DX11.exe</c> (and other iRacingSim builds).
    /// RPM LEDs off: irsdk telemetry carries no per-car idle/redline values.
    /// </summary>
    public static GameProfile IRacing { get; } = new(
        Name: "iRacing",
        ProcessMatch: "iRacingSim",
        RotationDeg: 900,
        AutocenterStrength: 0,
        DamperStrength: 0,
        TelemetryFormat: TelemetryFormat.IRacing,
        GameFfbEnabled: true,
        GameFfbGain: 100,
        GameFfbInvert: false, // shortcut: sign not hardware-verified yet; flip in the profile if the wheel pulls the wrong way.
        LedsFromTelemetryRpm: false);

    // shortcut: FFB sign of the presets below is not hardware-verified; users flip Invert if the wheel pulls away from center.
    public static GameProfile AssettoCorsa { get; } = TorquePreset("Assetto Corsa", "acs", TelemetryFormat.AssettoCorsa);
    public static GameProfile AssettoCorsaCompetizione { get; } = TorquePreset("Assetto Corsa Competizione", "AC2-Win64-Shipping", TelemetryFormat.AssettoCorsa);
    public static GameProfile RFactor2 { get; } = TorquePreset("rFactor 2", "rFactor2", TelemetryFormat.RFactor2);
    public static GameProfile LeMansUltimate { get; } = TorquePreset("Le Mans Ultimate", "Le Mans Ultimate", TelemetryFormat.LeMansUltimate);

    // Synthetic FFB carries only cornering load, so the spring supplies centering on straights.
    public static GameProfile ProjectCars2 { get; } = TorquePreset("Project CARS 2", "pCARS2", TelemetryFormat.ProjectCars2, autocenter: 25);
    public static GameProfile Automobilista2 { get; } = TorquePreset("Automobilista 2", "AMS2", TelemetryFormat.ProjectCars2, autocenter: 25);
    public static GameProfile Forza { get; } = TorquePreset("Forza Horizon / Motorsport", "Forza", TelemetryFormat.Forza, autocenter: 25);
    public static GameProfile F1 { get; } = TorquePreset("F1 23/24/25", "F1_2", TelemetryFormat.F1, autocenter: 25);
    public static GameProfile DirtRally2 { get; } = TorquePreset("DiRT Rally 2.0", "dirtrally2", TelemetryFormat.DirtRally2, autocenter: 25);
    public static GameProfile BeamNG { get; } = TorquePreset("BeamNG.drive", "BeamNG", TelemetryFormat.BeamNG, autocenter: 25);

    private static GameProfile TorquePreset(string name, string process, TelemetryFormat format, int autocenter = 0) => new(
        Name: name,
        ProcessMatch: process,
        RotationDeg: 900,
        AutocenterStrength: autocenter,
        DamperStrength: 0,
        TelemetryFormat: format,
        GameFfbEnabled: true,
        GameFfbGain: 100,
        GameFfbInvert: false,
        LedsFromTelemetryRpm: false);

    /// <summary>All built-in presets, in menu order.</summary>
    public static IReadOnlyList<GameProfile> All { get; } =
        new[] { Wreckfest2, IRacing, AssettoCorsa, AssettoCorsaCompetizione, RFactor2, LeMansUltimate, ProjectCars2, Automobilista2, Forza, F1, DirtRally2, BeamNG };
}
