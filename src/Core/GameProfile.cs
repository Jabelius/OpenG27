namespace OpenG27FFB.Core;

/// <summary>
/// A saved per-game wheel profile: rotation range, autocenter (spring) and
/// damper strength, applied automatically to the wheel when a matching game
/// process is detected running. <see cref="ProcessMatch"/> is matched
/// case-insensitively as a substring against running process names (e.g.
/// <c>"Wreckfest2"</c> matches the process named <c>Wreckfest2</c>).
/// <see cref="AutocenterStrength"/> and <see cref="DamperStrength"/> are
/// percentages, 0..100 (0 = off).
/// </summary>
public sealed record GameProfile(string Name, string ProcessMatch, int RotationDeg, int AutocenterStrength, int DamperStrength)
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
