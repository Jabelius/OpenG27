using System.Text.Json;

namespace OpenG27.Core;

/// <summary>
/// Loads/saves <see cref="DeviceConfig"/> as JSON. Defaults to
/// <c>%APPDATA%\OpenG27\config.json</c>, but the path is an optional
/// parameter on both methods so tests can point at a temp file instead of
/// touching the real user profile.
/// </summary>
public static class ConfigStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

    /// <summary>Default config file location: %APPDATA%\OpenG27\config.json.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "OpenG27",
        "config.json");

    /// <summary>
    /// Legacy (pre-rename) config location: %APPDATA%\OpenG27FFB\config.json.
    /// Used only for the one-time migration in <see cref="MigrateFromLegacy"/>.
    /// </summary>
    public static string LegacyDefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "OpenG27FFB",
        "config.json");

    /// <summary>
    /// One-time, best-effort migration of settings from the old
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
    /// Loads config from <paramref name="path"/> (or <see cref="DefaultPath"/>).
    /// Returns a fresh <see cref="DeviceConfig"/> with defaults if the file is
    /// missing, empty, or fails to parse — calibration should never crash on
    /// a missing/corrupt config file.
    /// </summary>
    public static DeviceConfig Load(string? path = null)
    {
        path ??= DefaultPath;

        // On the default path, migrate settings from the old OpenG27FFB folder.
        if (string.Equals(path, DefaultPath, StringComparison.OrdinalIgnoreCase))
            MigrateFromLegacy(DefaultPath, LegacyDefaultPath);

        try
        {
            if (!File.Exists(path))
                return new DeviceConfig();

            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
                return new DeviceConfig();

            return JsonSerializer.Deserialize<DeviceConfig>(json) ?? new DeviceConfig();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new DeviceConfig();
        }
    }

    /// <summary>Saves <paramref name="config"/> as JSON to <paramref name="path"/> (or <see cref="DefaultPath"/>), creating the directory if needed.</summary>
    public static void Save(DeviceConfig config, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        path ??= DefaultPath;

        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string json = JsonSerializer.Serialize(config, SerializerOptions);
        File.WriteAllText(path, json);
    }
}
