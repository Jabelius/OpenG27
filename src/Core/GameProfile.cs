namespace OpenG27FFB.Core;

/// <summary>
/// A saved per-game wheel profile: rotation range, autocenter (spring) and
/// damper strength, applied automatically to the wheel when a matching game
/// process is detected running. <see cref="ProcessMatch"/> is matched
/// case-insensitively as a substring against running process names (e.g.
/// <c>"Wreckfest2"</c> matches the process named <c>Wreckfest2</c>).
/// <see cref="AutocenterStrength"/> and <see cref="DamperStrength"/> are
/// percentages, 0..100 (0 = off).
///
/// The telemetry fields (<see cref="TelemetryEnabled"/> onward) are game-specific:
/// only games that emit Wreckfest 2 "Pino" UDP telemetry can use them, so they
/// all default OFF for generic profiles. The app only listens for telemetry,
/// streams Game-FFB, auto-ranges and drives RPM LEDs while THIS profile is the
/// active (detected) one — see the App layer's game-activation lifecycle. The
/// optional constructor parameters (with defaults) keep older 5-argument
/// profile JSON loadable: System.Text.Json fills any missing property from the
/// parameter's default value.
/// </summary>
/// <param name="TelemetryEnabled">Listen for WF2 "Pino" UDP telemetry while this profile is active.</param>
/// <param name="TelemetryPort">UDP port the listener binds on loopback (must match WF2's savegame telemetry config.json; default 23123).</param>
/// <param name="GameFfbEnabled">OPT-IN: stream the game's own ffbForce to the wheel as constant force (real collision/steering feel).</param>
/// <param name="GameFfbGain">Game-FFB strength percentage (0..150) applied on top of the master gain.</param>
/// <param name="GameFfbInvert">Flip the sign of the streamed game force if the wheel pushes the wrong way.</param>
/// <param name="AutoRangeFromGame">Auto-match the wheel's rotation range to the current car's steeringWheelLockToLock telemetry.</param>
/// <param name="LedsFromTelemetryRpm">Drive the rev/shift LEDs from live engine RPM while this profile is active (overriding the global LED source).</param>
public sealed record GameProfile(
    string Name,
    string ProcessMatch,
    int RotationDeg,
    int AutocenterStrength,
    int DamperStrength,
    bool TelemetryEnabled = false,
    int TelemetryPort = TelemetryListener.DefaultPort,
    bool GameFfbEnabled = false,
    int GameFfbGain = 100,
    bool GameFfbInvert = false,
    bool AutoRangeFromGame = false,
    bool LedsFromTelemetryRpm = false)
{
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
