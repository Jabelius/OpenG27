namespace OpenG27FFB.Core;

/// <summary>
/// The full set of user-tunable settings for a G27: axis calibration plus
/// rotation range, master FFB gain and steering deadzone. Persisted via
/// <see cref="ConfigStore"/>. All properties are mutable (rather than a
/// record) so the App layer can update individual fields in place (e.g. a
/// single calibration capture) and so <see cref="System.Text.Json"/> can
/// deserialize it without a matching constructor.
/// </summary>
public sealed class DeviceConfig
{
    public AxisCalibration Steering { get; set; } = AxisCalibration.Default;
    public PedalCalibration Throttle { get; set; } = PedalCalibration.Default;
    public PedalCalibration Brake { get; set; } = PedalCalibration.Default;
    public PedalCalibration Clutch { get; set; } = PedalCalibration.Default;

    /// <summary>Wheel rotation range in degrees, applied via <see cref="Lg4ffReports.SetRange"/>.</summary>
    public int RotationDeg { get; set; } = 900;

    /// <summary>Overall force-feedback output multiplier, 1.0 = 100%.</summary>
    public double MasterGain { get; set; } = 1.0;

    /// <summary>Half-width, in normalized units (0..1), of the steering deadzone around center.</summary>
    public double Deadzone { get; set; } = 0.02;
}
