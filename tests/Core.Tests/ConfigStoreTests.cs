using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class ConfigStoreTests : IDisposable
{
    private readonly string _tempPath;

    public ConfigStoreTests()
    {
        _tempPath = Path.Combine(Path.GetTempPath(), $"OpenG27FFB.Tests.{Guid.NewGuid():N}", "config.json");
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

        Assert.Equal(PedalChannel.Idx8, config.PedalRoles.Throttle);
        Assert.Equal(PedalChannel.Idx7, config.PedalRoles.Brake);
        Assert.Equal(PedalChannel.Idx6, config.PedalRoles.Clutch);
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
    public void Load_defaults_telemetry_and_game_ffb_fields_for_back_compat()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath, "{ \"RotationDeg\": 720 }");

        DeviceConfig config = ConfigStore.Load(_tempPath);

        // Telemetry on by default; port defaults to WF2's 23123.
        Assert.True(config.TelemetryEnabled);
        Assert.Equal(23123, config.TelemetryPort);
        // Game FFB OFF by default (safety); gain 100; invert off.
        Assert.False(config.GameFfbEnabled);
        Assert.Equal(100, config.GameFfbGain);
        Assert.False(config.GameFfbInvert);
    }

    [Fact]
    public void Save_then_load_round_trips_telemetry_and_game_ffb_fields()
    {
        var original = new DeviceConfig
        {
            TelemetryEnabled = false,
            TelemetryPort = 24000,
            GameFfbEnabled = true,
            GameFfbGain = 130,
            GameFfbInvert = true,
        };

        ConfigStore.Save(original, _tempPath);
        DeviceConfig loaded = ConfigStore.Load(_tempPath);

        Assert.False(loaded.TelemetryEnabled);
        Assert.Equal(24000, loaded.TelemetryPort);
        Assert.True(loaded.GameFfbEnabled);
        Assert.Equal(130, loaded.GameFfbGain);
        Assert.True(loaded.GameFfbInvert);
    }

    [Fact]
    public void Save_then_load_round_trips_GameTelemetry_rpm_led_source()
    {
        var original = new DeviceConfig { RpmLedSource = RpmLedSource.GameTelemetry };

        ConfigStore.Save(original, _tempPath);
        DeviceConfig loaded = ConfigStore.Load(_tempPath);

        Assert.Equal(RpmLedSource.GameTelemetry, loaded.RpmLedSource);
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
}
