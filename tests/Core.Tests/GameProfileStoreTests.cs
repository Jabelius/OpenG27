using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class GameProfileStoreTests : IDisposable
{
    private readonly string _tempPath;

    public GameProfileStoreTests()
    {
        _tempPath = Path.Combine(Path.GetTempPath(), $"OpenG27FFB.Tests.{Guid.NewGuid():N}", "game-profiles.json");
    }

    public void Dispose()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_tempPath);
            if (dir is not null && Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch
        {
            // best effort cleanup
        }
    }

    [Fact]
    public void Load_returns_default_wreckfest2_profile_when_file_missing()
    {
        List<GameProfile> profiles = GameProfileStore.Load(_tempPath);

        GameProfile profile = Assert.Single(profiles);
        Assert.Equal("Wreckfest 2", profile.Name);
        Assert.Equal("Wreckfest2", profile.ProcessMatch);
        Assert.Equal(540, profile.RotationDeg);
        Assert.Equal(0, profile.AutocenterStrength);
        Assert.Equal(0, profile.DamperStrength);
    }

    [Fact]
    public void Load_returns_defaults_when_file_is_corrupt()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath, "{ not valid json ][");

        List<GameProfile> profiles = GameProfileStore.Load(_tempPath);

        Assert.Single(profiles);
    }

    [Fact]
    public void Save_then_load_round_trips_all_fields()
    {
        var original = new List<GameProfile>
        {
            new("Wreckfest 2", "Wreckfest2", 540, 0, 0),
            new("Assetto Corsa", "acs", 900, 60, 20),
        };

        GameProfileStore.Save(original, _tempPath);
        List<GameProfile> loaded = GameProfileStore.Load(_tempPath);

        Assert.Equal(original, loaded);
    }

    [Fact]
    public void Save_creates_directory_if_missing()
    {
        Assert.False(File.Exists(_tempPath));

        GameProfileStore.Save(new List<GameProfile>(), _tempPath);

        Assert.True(File.Exists(_tempPath));
    }

    [Fact]
    public void Save_empty_list_then_load_returns_empty_list_not_defaults()
    {
        GameProfileStore.Save(new List<GameProfile>(), _tempPath);

        List<GameProfile> loaded = GameProfileStore.Load(_tempPath);

        Assert.Empty(loaded);
    }

    [Fact]
    public void Default_wreckfest2_profile_has_telemetry_off_by_default()
    {
        // We seed nothing automatically: the default WF2 profile ships as a plain
        // profile with no telemetry format; the user opts in via presets or editing.
        GameProfile profile = Assert.Single(GameProfileStore.Load(_tempPath));

        Assert.Equal(TelemetryFormat.None, profile.TelemetryFormat);
        Assert.False(profile.IsTelemetryCapable);
        Assert.False(profile.GameFfbEnabled);
        Assert.Equal(100, profile.GameFfbGain);
        Assert.False(profile.GameFfbInvert);
        Assert.False(profile.AutoRangeFromGame);
        Assert.False(profile.LedsFromTelemetryRpm);
    }

    [Fact]
    public void Save_then_load_round_trips_telemetry_format_and_tunables()
    {
        var original = new List<GameProfile>
        {
            new(
                Name: "Wreckfest 2",
                ProcessMatch: "Wreckfest2",
                RotationDeg: 900,
                AutocenterStrength: 0,
                DamperStrength: 0,
                TelemetryFormat: TelemetryFormat.WreckfestPino,
                GameFfbEnabled: true,
                GameFfbGain: 130,
                GameFfbInvert: true,
                AutoRangeFromGame: true,
                LedsFromTelemetryRpm: true),
        };

        GameProfileStore.Save(original, _tempPath);
        List<GameProfile> loaded = GameProfileStore.Load(_tempPath);

        // Record value-equality covers every field, including the format.
        Assert.Equal(original, loaded);

        GameProfile p = Assert.Single(loaded);
        Assert.Equal(TelemetryFormat.WreckfestPino, p.TelemetryFormat);
        Assert.True(p.IsTelemetryCapable);
        Assert.True(p.GameFfbEnabled);
        Assert.Equal(130, p.GameFfbGain);
        Assert.True(p.GameFfbInvert);
        Assert.True(p.AutoRangeFromGame);
        Assert.True(p.LedsFromTelemetryRpm);
    }

    [Fact]
    public void Load_defaults_telemetry_format_none_for_old_5_field_json_back_compat()
    {
        // Older profile JSON only had Name/ProcessMatch/Rotation/Autocenter/Damper.
        // System.Text.Json fills the optional constructor params from their
        // defaults (TelemetryFormat = None).
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath,
            "[ { \"Name\": \"Wreckfest 2\", \"ProcessMatch\": \"Wreckfest2\", " +
            "\"RotationDeg\": 540, \"AutocenterStrength\": 0, \"DamperStrength\": 0 } ]");

        GameProfile profile = Assert.Single(GameProfileStore.Load(_tempPath));

        Assert.Equal("Wreckfest 2", profile.Name);
        Assert.Equal(540, profile.RotationDeg);
        Assert.Equal(TelemetryFormat.None, profile.TelemetryFormat);
        Assert.False(profile.IsTelemetryCapable);
        Assert.False(profile.GameFfbEnabled);
        Assert.Equal(100, profile.GameFfbGain);
        Assert.False(profile.GameFfbInvert);
        Assert.False(profile.AutoRangeFromGame);
        Assert.False(profile.LedsFromTelemetryRpm);
    }

    [Fact]
    public void Load_ignores_removed_telemetry_props_from_old_json_back_compat()
    {
        // Old JSON carried the now-removed TelemetryEnabled/TelemetryPort props.
        // System.Text.Json ignores unknown properties, so loading must not throw
        // and TelemetryFormat defaults to None.
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath,
            "[ { \"Name\": \"Wreckfest 2\", \"ProcessMatch\": \"Wreckfest2\", " +
            "\"RotationDeg\": 540, \"AutocenterStrength\": 0, \"DamperStrength\": 0, " +
            "\"TelemetryEnabled\": true, \"TelemetryPort\": 24000, " +
            "\"GameFfbEnabled\": true, \"GameFfbGain\": 120 } ]");

        GameProfile profile = Assert.Single(GameProfileStore.Load(_tempPath));

        Assert.Equal("Wreckfest 2", profile.Name);
        Assert.Equal(TelemetryFormat.None, profile.TelemetryFormat);
        // Known-but-still-present tunables are honored; the removed ones are dropped.
        Assert.True(profile.GameFfbEnabled);
        Assert.Equal(120, profile.GameFfbGain);
    }

    [Fact]
    public void Wreckfest2_preset_produces_ready_to_use_profile()
    {
        GameProfile preset = GameProfilePresets.Wreckfest2;

        Assert.Equal("Wreckfest 2", preset.Name);
        Assert.Equal("Wreckfest2", preset.ProcessMatch);
        Assert.Equal(900, preset.RotationDeg);
        Assert.Equal(0, preset.AutocenterStrength);
        Assert.Equal(0, preset.DamperStrength);
        Assert.Equal(TelemetryFormat.WreckfestPino, preset.TelemetryFormat);
        Assert.True(preset.IsTelemetryCapable);
        Assert.True(preset.GameFfbEnabled);
        Assert.Equal(100, preset.GameFfbGain);
        Assert.True(preset.GameFfbInvert); // WF2 ffbForce sign is opposite the G27 constant-force direction.
        Assert.True(preset.AutoRangeFromGame);
        Assert.True(preset.LedsFromTelemetryRpm);

        // The Pino format's static port is the WF2 default (23123).
        Assert.Equal(TelemetryListener.DefaultPort, TelemetryFormats.PortFor(preset.TelemetryFormat));
        Assert.Contains(preset, GameProfilePresets.All);
    }

    [Fact]
    public void Preset_round_trips_through_the_store()
    {
        var original = new List<GameProfile> { GameProfilePresets.Wreckfest2 };

        GameProfileStore.Save(original, _tempPath);
        List<GameProfile> loaded = GameProfileStore.Load(_tempPath);

        Assert.Equal(original, loaded);
    }
}
