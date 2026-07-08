using OpenG27.Core;
using Xunit;

namespace Core.Tests;

public class ConfigStoreTests : IDisposable
{
    private readonly string _tempPath;

    public ConfigStoreTests()
    {
        _tempPath = Path.Combine(Path.GetTempPath(), $"OpenG27.Tests.{Guid.NewGuid():N}", "config.json");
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
    public void Load_returns_defaults_when_file_missing()
    {
        DeviceConfig config = ConfigStore.Load(_tempPath);

        Assert.Equal(900, config.RotationDeg);
        Assert.Equal(1.0, config.MasterGain, 3);
        Assert.Equal(0.02, config.Deadzone, 3);
        Assert.Equal(0, config.AutocenterStrength);
        Assert.Equal(0, config.DamperStrength);
    }

    [Fact]
    public void Load_returns_defaults_when_file_is_corrupt()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath, "{ not valid json ][");

        DeviceConfig config = ConfigStore.Load(_tempPath);

        Assert.Equal(900, config.RotationDeg);
    }

    [Fact]
    public void Save_then_load_round_trips_all_fields()
    {
        var original = new DeviceConfig
        {
            Steering = new AxisCalibration(Left: 0x1234, Center: 0x8001, Right: 0xEDCB),
            Throttle = new PedalCalibration(Rest: 0xFE, Pressed: 0x01),
            Brake = new PedalCalibration(Rest: 0xFD, Pressed: 0x02),
            Clutch = new PedalCalibration(Rest: 0xFC, Pressed: 0x03),
            RotationDeg = 540,
            MasterGain = 1.25,
            Deadzone = 0.07,
            AutocenterStrength = 40,
            DamperStrength = 25,
        };

        ConfigStore.Save(original, _tempPath);
        DeviceConfig loaded = ConfigStore.Load(_tempPath);

        Assert.Equal(original.Steering.Left, loaded.Steering.Left);
        Assert.Equal(original.Steering.Center, loaded.Steering.Center);
        Assert.Equal(original.Steering.Right, loaded.Steering.Right);
        Assert.Equal(original.Throttle.Rest, loaded.Throttle.Rest);
        Assert.Equal(original.Throttle.Pressed, loaded.Throttle.Pressed);
        Assert.Equal(original.Brake.Rest, loaded.Brake.Rest);
        Assert.Equal(original.Clutch.Pressed, loaded.Clutch.Pressed);
        Assert.Equal(original.RotationDeg, loaded.RotationDeg);
        Assert.Equal(original.MasterGain, loaded.MasterGain, 3);
        Assert.Equal(original.Deadzone, loaded.Deadzone, 3);
        Assert.Equal(original.AutocenterStrength, loaded.AutocenterStrength);
        Assert.Equal(original.DamperStrength, loaded.DamperStrength);
    }

    [Fact]
    public void Load_defaults_PedalRoles_to_hardware_confirmed_mapping_when_missing_from_json_back_compat()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath, "{ \"RotationDeg\": 720 }");

        DeviceConfig config = ConfigStore.Load(_tempPath);

        Assert.Equal(PedalChannel.Idx6, config.PedalRoles.Throttle);
        Assert.Equal(PedalChannel.Idx7, config.PedalRoles.Brake);
        Assert.Equal(PedalChannel.Idx8, config.PedalRoles.Clutch);
    }

    [Fact]
    public void Save_then_load_round_trips_a_custom_PedalRoles_mapping()
    {
        var original = new DeviceConfig
        {
            PedalRoles = new PedalRoleMapping
            {
                Throttle = PedalChannel.Idx6,
                Brake = PedalChannel.Idx8,
                Clutch = PedalChannel.Idx7
            }
        };

        ConfigStore.Save(original, _tempPath);
        DeviceConfig loaded = ConfigStore.Load(_tempPath);

        Assert.Equal(PedalChannel.Idx6, loaded.PedalRoles.Throttle);
        Assert.Equal(PedalChannel.Idx8, loaded.PedalRoles.Brake);
        Assert.Equal(PedalChannel.Idx7, loaded.PedalRoles.Clutch);
    }

    [Fact]
    public void Load_defaults_new_fields_to_zero_when_missing_from_json_back_compat()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath, "{ \"RotationDeg\": 720, \"MasterGain\": 1.0, \"Deadzone\": 0.02 }");

        DeviceConfig config = ConfigStore.Load(_tempPath);

        Assert.Equal(720, config.RotationDeg);
        Assert.Equal(0, config.AutocenterStrength);
        Assert.Equal(0, config.DamperStrength);
    }

    [Fact]
    public void Load_defaults_AutoConnectOnStartup_to_true_when_missing_from_json_back_compat()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath, "{ \"RotationDeg\": 720 }");

        DeviceConfig config = ConfigStore.Load(_tempPath);

        Assert.True(config.AutoConnectOnStartup);
    }

    [Fact]
    public void Save_then_load_round_trips_AutoConnectOnStartup_false()
    {
        var original = new DeviceConfig { AutoConnectOnStartup = false };

        ConfigStore.Save(original, _tempPath);
        DeviceConfig loaded = ConfigStore.Load(_tempPath);

        Assert.False(loaded.AutoConnectOnStartup);
    }

    [Fact]
    public void Save_creates_directory_if_missing()
    {
        Assert.False(File.Exists(_tempPath));

        ConfigStore.Save(new DeviceConfig(), _tempPath);

        Assert.True(File.Exists(_tempPath));
    }

    [Fact]
    public void Load_defaults_FrictionStrength_and_RpmLedPercent_to_zero_when_missing_from_json_back_compat()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath, "{ \"RotationDeg\": 720 }");

        DeviceConfig config = ConfigStore.Load(_tempPath);

        Assert.Equal(0, config.FrictionStrength);
        Assert.Equal(0, config.RpmLedPercent);
        Assert.Equal(RpmLedSource.Manual, config.RpmLedSource);
    }

    [Fact]
    public void Save_then_load_round_trips_RpmLedSource()
    {
        var original = new DeviceConfig { RpmLedSource = RpmLedSource.Throttle };

        ConfigStore.Save(original, _tempPath);
        DeviceConfig loaded = ConfigStore.Load(_tempPath);

        Assert.Equal(RpmLedSource.Throttle, loaded.RpmLedSource);
    }

    [Fact]
    public void Save_then_load_round_trips_FrictionStrength_and_RpmLedPercent()
    {
        var original = new DeviceConfig
        {
            FrictionStrength = 35,
            RpmLedPercent = 60
        };

        ConfigStore.Save(original, _tempPath);
        DeviceConfig loaded = ConfigStore.Load(_tempPath);

        Assert.Equal(35, loaded.FrictionStrength);
        Assert.Equal(60, loaded.RpmLedPercent);
    }

    [Fact]
    public void Load_ignores_removed_global_telemetry_fields_from_old_json_back_compat()
    {
        // Telemetry/Game-FFB/auto-range are now per-game-profile; older config
        // JSON that still carries the removed global fields must still load
        // (System.Text.Json ignores unknown properties by default).
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath,
            "{ \"RotationDeg\": 720, \"AutoRangeFromGame\": true, \"TelemetryEnabled\": false, " +
            "\"TelemetryPort\": 24000, \"GameFfbEnabled\": true, \"GameFfbGain\": 130, \"GameFfbInvert\": true }");

        DeviceConfig config = ConfigStore.Load(_tempPath);

        // The known field still loads; the removed ones are simply dropped.
        Assert.Equal(720, config.RotationDeg);
        Assert.Equal(RpmLedSource.Manual, config.RpmLedSource);
    }

    [Fact]
    public void Load_defaults_LedBlinkIntervalMs_to_100_when_missing_from_json_back_compat()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath, "{ \"RotationDeg\": 720 }");

        DeviceConfig config = ConfigStore.Load(_tempPath);

        Assert.Equal(100, config.LedBlinkIntervalMs);
    }

    [Fact]
    public void Save_then_load_round_trips_LedBlinkIntervalMs()
    {
        var original = new DeviceConfig { LedBlinkIntervalMs = 250 };

        ConfigStore.Save(original, _tempPath);
        DeviceConfig loaded = ConfigStore.Load(_tempPath);

        Assert.Equal(250, loaded.LedBlinkIntervalMs);
    }

    [Fact]
    public void Save_then_load_round_trips_per_pedal_deadzone()
    {
        var original = new DeviceConfig
        {
            Throttle = new PedalCalibration(Rest: 0xFE, Pressed: 0x01, Deadzone: 0.05),
            Brake = new PedalCalibration(Rest: 0xFD, Pressed: 0x02, Deadzone: 0.10),
            Clutch = new PedalCalibration(Rest: 0xFC, Pressed: 0x03, Deadzone: 0.15)
        };

        ConfigStore.Save(original, _tempPath);
        DeviceConfig loaded = ConfigStore.Load(_tempPath);

        Assert.Equal(0.05, loaded.Throttle.Deadzone, 3);
        Assert.Equal(0.10, loaded.Brake.Deadzone, 3);
        Assert.Equal(0.15, loaded.Clutch.Deadzone, 3);
    }

    [Fact]
    public void MigrateFromLegacy_copies_old_file_when_new_missing_and_keeps_old()
    {
        string legacyPath = Path.Combine(Path.GetDirectoryName(_tempPath)!, "legacy", "config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
        File.WriteAllText(legacyPath, "{\"RotationDeg\":540}");

        ConfigStore.MigrateFromLegacy(_tempPath, legacyPath);

        // New file now exists with the legacy content, and the old file survives.
        Assert.True(File.Exists(_tempPath));
        Assert.True(File.Exists(legacyPath));
        Assert.Equal(540, ConfigStore.Load(_tempPath).RotationDeg);
    }

    [Fact]
    public void MigrateFromLegacy_does_not_overwrite_existing_new_file()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath, "{\"RotationDeg\":900}");

        string legacyPath = Path.Combine(Path.GetDirectoryName(_tempPath)!, "legacy", "config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
        File.WriteAllText(legacyPath, "{\"RotationDeg\":540}");

        ConfigStore.MigrateFromLegacy(_tempPath, legacyPath);

        // Existing new file must win; legacy value is ignored.
        Assert.Equal(900, ConfigStore.Load(_tempPath).RotationDeg);
    }

    [Fact]
    public void MigrateFromLegacy_is_noop_when_legacy_missing()
    {
        string legacyPath = Path.Combine(Path.GetDirectoryName(_tempPath)!, "legacy", "config.json");

        ConfigStore.MigrateFromLegacy(_tempPath, legacyPath);

        Assert.False(File.Exists(_tempPath));
    }
}
