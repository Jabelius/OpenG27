namespace OpenG27.Core;

/// <summary>
/// The telemetry wire format a game emits. Telemetry-capability of a
/// <see cref="GameProfile"/> is expressed by this format, not a bool: a profile
/// is telemetry-capable iff <see cref="TelemetryFormat"/> is not
/// <see cref="None"/>. The listener PORT is a STATIC property of the format
/// (see <see cref="TelemetryFormats.PortFor"/>), never a user field.
/// </summary>
public enum TelemetryFormat
{
    /// <summary>No telemetry — a generic game profile (rotation/autocenter/damper only).</summary>
    None = 0,

    /// <summary>Wreckfest 2 "Pino" UDP telemetry (loopback UDP 23123).</summary>
    WreckfestPino = 1,

    /// <summary>iRacing shared-memory telemetry (irsdk).</summary>
    IRacing = 2,

    /// <summary>Assetto Corsa / Assetto Corsa Competizione shared memory (acpmf_physics).</summary>
    AssettoCorsa = 3,

    /// <summary>rFactor 2 via the rF2SharedMemoryMapPlugin.</summary>
    RFactor2 = 4,

    /// <summary>Le Mans Ultimate built-in shared memory (LMU_Data).</summary>
    LeMansUltimate = 5,

    /// <summary>Project CARS 2 / Automobilista 2 shared memory ($pcars2$); synthetic FFB from lateral acceleration.</summary>
    ProjectCars2 = 6,

    /// <summary>Forza Horizon 4/5 / Forza Motorsport "Data Out" UDP; synthetic FFB.</summary>
    Forza = 7,

    /// <summary>EA F1 23/24/25 UDP telemetry; synthetic FFB.</summary>
    F1 = 8,

    /// <summary>DiRT Rally 2.0 UDP (extradata=3); synthetic FFB.</summary>
    DirtRally2 = 9,

    /// <summary>BeamNG.drive MotionSim UDP; synthetic FFB.</summary>
    BeamNG = 10,
}

/// <summary>
/// Static, format-derived telemetry facts. The UDP port and parser are a
/// property of the <see cref="TelemetryFormat"/>, not something the user types.
/// </summary>
public static class TelemetryFormats
{
    /// <summary>
    /// The loopback UDP port a UDP format is received on — the game's own default where it has one
    /// (Forza has none; 5300 is the common choice). Shared-memory formats don't use it.
    /// </summary>
    public static int PortFor(TelemetryFormat format) => format switch
    {
        TelemetryFormat.Forza => 5300,
        TelemetryFormat.F1 or TelemetryFormat.DirtRally2 => 20777,
        TelemetryFormat.BeamNG => 4444,
        _ => TelemetryListener.DefaultPort,
    };

    /// <summary>
    /// The Main-packet parser for a format: maps a datagram to a
    /// <see cref="Wf2Telemetry"/>. Null for <see cref="TelemetryFormat.None"/>.
    /// </summary>
    public static TelemetryTryParse? ParserFor(TelemetryFormat format) => format switch
    {
        TelemetryFormat.WreckfestPino => PinoTelemetry.TryParseMain,
        TelemetryFormat.Forza => UdpGameTelemetry.TryParseForza,
        TelemetryFormat.F1 => UdpGameTelemetry.TryParseF1,
        TelemetryFormat.DirtRally2 => UdpGameTelemetry.TryParseDirtRally2,
        TelemetryFormat.BeamNG => UdpGameTelemetry.TryParseBeamNG,
        _ => null,
    };

    /// <summary>Short human-readable label for a format, for UI menus/labels.</summary>
    public static string DisplayName(TelemetryFormat format) => format switch
    {
        TelemetryFormat.WreckfestPino => "Wreckfest 2 (Pino)",
        TelemetryFormat.IRacing => "iRacing",
        TelemetryFormat.AssettoCorsa => "Assetto Corsa / ACC",
        TelemetryFormat.RFactor2 => "rFactor 2 (plugin)",
        TelemetryFormat.LeMansUltimate => "Le Mans Ultimate",
        TelemetryFormat.ProjectCars2 => "Project CARS 2 / AMS2 (synthetic FFB)",
        TelemetryFormat.Forza => "Forza Horizon / Motorsport (synthetic FFB)",
        TelemetryFormat.F1 => "F1 23/24/25 (synthetic FFB)",
        TelemetryFormat.DirtRally2 => "DiRT Rally 2.0 (synthetic FFB)",
        TelemetryFormat.BeamNG => "BeamNG.drive (synthetic FFB)",
        _ => "None",
    };

    /// <summary>Where a format's data arrives, for status labels (e.g. "UDP 23123").</summary>
    public static string TransportLabel(TelemetryFormat format) => format switch
    {
        _ when ParserFor(format) is not null => $"UDP {PortFor(format)}",
        _ => "shared memory",
    };

    /// <summary>Creates the (not yet started) telemetry source for a telemetry-capable format.</summary>
    public static ITelemetrySource CreateSource(TelemetryFormat format) => format switch
    {
        TelemetryFormat.IRacing => new IRacingTelemetry(),
        TelemetryFormat.AssettoCorsa => SharedMemoryTelemetry.AssettoCorsa(),
        TelemetryFormat.RFactor2 => SharedMemoryTelemetry.RFactor2(),
        TelemetryFormat.LeMansUltimate => SharedMemoryTelemetry.LeMansUltimate(),
        TelemetryFormat.ProjectCars2 => SharedMemoryTelemetry.ProjectCars2(),
        _ => new TelemetryListener(PortFor(format), ParserFor(format), raiseOnChangeOnly: format != TelemetryFormat.WreckfestPino),
    };
}

/// <summary>Delegate matching <see cref="PinoTelemetry.TryParseMain"/> so a format can carry its parser.</summary>
public delegate bool TelemetryTryParse(ReadOnlySpan<byte> datagram, out Wf2Telemetry telemetry);

/// <summary>
/// A saved per-game wheel profile: rotation range, autocenter (spring) and
/// damper strength, applied automatically to the wheel when a matching game
/// process is detected running. <see cref="ProcessMatch"/> is matched
/// case-insensitively as a substring against running process names (e.g.
/// <c>"Wreckfest2"</c> matches the process named <c>Wreckfest2</c>).
/// <see cref="AutocenterStrength"/> and <see cref="DamperStrength"/> are
/// percentages, 0..100 (0 = off).
///
/// Telemetry-capability is expressed by <see cref="TelemetryFormat"/>: a profile
/// is telemetry-capable iff it is not <see cref="TelemetryFormat.None"/>. The
/// listener port is derived statically from the format (see
/// <see cref="TelemetryFormats.PortFor"/>) — it is NOT a user field. The tunables
/// (<see cref="GameFfbEnabled"/> onward) only take effect while a telemetry-capable
/// profile is the active (detected) one — see the App layer's game-activation
/// lifecycle. The optional constructor parameters (with defaults) keep older
/// 5-argument profile JSON loadable, and older JSON carrying the removed
/// <c>TelemetryEnabled</c>/<c>TelemetryPort</c> properties still loads because
/// System.Text.Json ignores unknown properties.
/// </summary>
/// <param name="TelemetryFormat">Which telemetry wire format this game emits; <see cref="TelemetryFormat.None"/> for generic games (no telemetry UI, no listener).</param>
/// <param name="GameFfbEnabled">OPT-IN: stream the game's own ffbForce to the wheel as constant force (real collision/steering feel).</param>
/// <param name="GameFfbGain">Game-FFB strength percentage (0..150) applied on top of the master gain.</param>
/// <param name="GameFfbInvert">Flip the sign of the streamed game force if the wheel pushes the wrong way.</param>
/// <param name="LedsFromTelemetryRpm">Drive the rev/shift LEDs from live engine RPM while this profile is active (overriding the global LED source).</param>
public sealed record GameProfile(
    string Name,
    string ProcessMatch,
    int RotationDeg,
    int AutocenterStrength,
    int DamperStrength,
    TelemetryFormat TelemetryFormat = TelemetryFormat.None,
    bool GameFfbEnabled = false,
    int GameFfbGain = 100,
    bool GameFfbInvert = false,
    bool LedsFromTelemetryRpm = false)
{
    /// <summary>True when this profile emits telemetry the app can listen for.</summary>
    public bool IsTelemetryCapable => TelemetryFormat != TelemetryFormat.None;

    /// <summary>
    /// Pure matcher: returns the first profile (in list order) whose
    /// <see cref="ProcessMatch"/> is a case-insensitive substring of any name
    /// in <paramref name="runningProcessNames"/>, or null if none match.
    /// </summary>
    public static GameProfile? MatchProcess(IEnumerable<string> runningProcessNames, IReadOnlyList<GameProfile> profiles)
    {
        // Materialize once — profiles is typically small, running names may
        // come from a live process snapshot that shouldn't be enumerated
        // once per profile.
        var names = runningProcessNames as ICollection<string> ?? runningProcessNames.ToList();

        foreach (GameProfile profile in profiles)
        {
            if (string.IsNullOrEmpty(profile.ProcessMatch))
                continue;

            foreach (string name in names)
            {
                if (!string.IsNullOrEmpty(name) &&
                    name.Contains(profile.ProcessMatch, StringComparison.OrdinalIgnoreCase))
                {
                    return profile;
                }
            }
        }

        return null;
    }
}
