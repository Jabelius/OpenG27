namespace OpenG27FFB.Core;

/// <summary>
/// Raw (uncalibrated) values decoded straight from a G27 input report, per
/// the confirmed mapping validated on hardware via the live monitor:
/// idx4/idx5 = steering (16-bit little-endian, rest/center approx 0x8000),
/// idx6/idx7/idx8 = throttle/brake/clutch pedal bytes (rest approx 0xFF,
/// fully pressed approx 0x00 — inverted). Calibration (see
/// <see cref="AxisCalibration"/>/<see cref="PedalCalibration"/>) turns these
/// raw values into normalized ranges; this type carries no scale.
/// </summary>
public readonly record struct G27RawState(ushort Steering, byte Pedal0, byte Pedal1, byte Pedal2);

/// <summary>
/// Pure decoder for the 12-byte G27 native-mode input report.
/// </summary>
public static class G27ReportParser
{
    /// <summary>Minimum report length required to read idx0..idx8 (steering + all three pedals).</summary>
    public const int MinLength = 9;

    /// <summary>
    /// Decodes steering (idx4 low byte, idx5 high byte) and the three pedal
    /// bytes (idx6/idx7/idx8) from a raw input report.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="report"/> is shorter than <see cref="MinLength"/> bytes — guards
    /// against an <see cref="IndexOutOfRangeException"/> from a malformed/short read.
    /// </exception>
    public static G27RawState Parse(byte[] report)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.Length < MinLength)
        {
            throw new ArgumentException(
                $"Report too short: expected at least {MinLength} bytes, got {report.Length}.",
                nameof(report));
        }

        ushort steering = (ushort)(report[4] | (report[5] << 8));
        return new G27RawState(steering, report[6], report[7], report[8]);
    }
}
