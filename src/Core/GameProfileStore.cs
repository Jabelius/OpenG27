using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenG27.Core;

/// <summary>
/// Loads/saves the list of <see cref="GameProfile"/>s as JSON. Defaults to
/// <c>%APPDATA%\OpenG27\game-profiles.json</c>, but the path is an
/// optional parameter on both methods so tests can point at a temp file
/// instead of touching the real user profile.
/// </summary>
public static class GameProfileStore
{
    // Enums are written by name (e.g. "WreckfestPino") for a readable, forward-
    // compatible file. The same options are used to load so names round-trip.
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Default game-profiles file location: %APPDATA%\OpenG27\game-profiles.json.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "OpenG27",
        "game-profiles.json");

    /// <summary>
    /// Legacy (pre-rename) game-profiles location: %APPDATA%\OpenG27FFB\game-profiles.json.
    /// Used only for the one-time migration in <see cref="MigrateFromLegacy"/>.
    /// </summary>
    public static string LegacyDefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "OpenG27FFB",
        "game-profiles.json");

    /// <summary>
    /// One-time, best-effort migration of profiles from the old
    /// %APPDATA%\OpenG27FFB location to the new %APPDATA%\OpenG27 location.
    /// Copies <paramref name="legacyPath"/> to <paramref name="newPath"/> only
    /// when the new file does not yet exist and the legacy file does. The old
    /// file is left in place. Any failure is swallowed so a load never breaks.
    /// </summary>
    public static void MigrateFromLegacy(string newPath, string legacyPath)
    {
        try
        {
            if (File.Exists(newPath) || !File.Exists(legacyPath))
                return;

            string? dir = Path.GetDirectoryName(newPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            File.Copy(legacyPath, newPath);
        }
        catch
        {
            // Best-effort: migration must never prevent loading.
        }
    }

    /// <summary>
    /// Loads profiles from <paramref name="path"/> (or <see cref="DefaultPath"/>).
    /// Returns a default list (a single Wreckfest 2 profile) if the file is
    /// missing, empty, or fails to parse — profile loading should never crash
    /// on a missing/corrupt file.
    /// </summary>
    public static List<GameProfile> Load(string? path = null)
    {
        path ??= DefaultPath;

        // On the default path, migrate profiles from the old OpenG27FFB folder.
        if (string.Equals(path, DefaultPath, StringComparison.OrdinalIgnoreCase))
            MigrateFromLegacy(DefaultPath, LegacyDefaultPath);

        try
        {
            if (!File.Exists(path))
                return DefaultProfiles();

            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
                return DefaultProfiles();

            return JsonSerializer.Deserialize<List<GameProfile>>(json, SerializerOptions) ?? DefaultProfiles();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return DefaultProfiles();
        }
    }

    /// <summary>Saves <paramref name="profiles"/> as JSON to <paramref name="path"/> (or <see cref="DefaultPath"/>), creating the directory if needed.</summary>
    public static void Save(IReadOnlyList<GameProfile> profiles, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        path ??= DefaultPath;

        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string json = JsonSerializer.Serialize(profiles, SerializerOptions);
        File.WriteAllText(path, json);
    }

    private static List<GameProfile> DefaultProfiles() =>
        new() { new GameProfile(Name: "Wreckfest 2", ProcessMatch: "Wreckfest2", RotationDeg: 540, AutocenterStrength: 0, DamperStrength: 0) };
}
