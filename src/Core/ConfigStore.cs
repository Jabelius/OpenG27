using System.Text.Json;

namespace OpenG27FFB.Core;

/// <summary>
/// Loads/saves <see cref="DeviceConfig"/> as JSON. Defaults to
/// <c>%APPDATA%\OpenG27FFB\config.json</c>, but the path is an optional
/// parameter on both methods so tests can point at a temp file instead of
/// touching the real user profile.
/// </summary>
public static class ConfigStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

    /// <summary>Default config file location: %APPDATA%\OpenG27FFB\config.json.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "OpenG27FFB",
        "config.json");

    /// <summary>
    /// Loads config from <paramref name="path"/> (or <see cref="DefaultPath"/>).
    /// Returns a fresh <see cref="DeviceConfig"/> with defaults if the file is
    /// missing, empty, or fails to parse — calibration should never crash on
    /// a missing/corrupt config file.
    /// </summary>
    public static DeviceConfig Load(string? path = null)
    {
        path ??= DefaultPath;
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
