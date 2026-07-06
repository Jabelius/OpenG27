namespace OpenG27FFB.Core;

/// <summary>
/// Raw (uncalibrated) values decoded straight from a G27 input report, per
/// the confirmed mapping validated on hardware via the live monitor:
/// idx4/idx5 = steering (16-bit little-endian, rest/center approx 0x8000),
/// idx6/idx7/idx8 = clutch/brake/throttle pedal bytes (rest approx 0xFF,
/// fully pressed approx 0x00 — inverted), hardware-confirmed via the live
/// monitor: idx6=clutch, idx7=brake, idx8=throttle. See
/// <see cref="G27RawState.Throttle"/>/<see cref="G27RawState.Brake"/>/
/// <see cref="G27RawState.Clutch"/> for the semantic accessors; the raw
/// Pedal0/Pedal1/Pedal2 fields keep their original idx6/idx7/idx8 meaning
/// for compatibility. Calibration (see
/// <see cref="AxisCalibration"/>/<see cref="PedalCalibration"/>) turns these
/// raw values into normalized ranges; this type carries no scale.
/// </summary>
/// <param name="Buttons">
/// Best-effort raw button/gear bitmask, packed little-endian starting at
/// <see cref="G27ReportParser.ButtonsStartIndex"/> (bit 0 = LSB of that
/// byte). The exact bit-to-physical-button mapping has not been reverse
/// engineered yet — this is a placeholder good enough to forward "some bit
/// changed" into vJoy buttons until a hardware-verified mapping lands.
/// Defaults to 0 for reports shorter than <see cref="G27ReportParser.ButtonsStartIndex"/> + 1 bytes.
/// </param>
public readonly record struct G27RawState(ushort Steering, byte Pedal0, byte Pedal1, byte Pedal2, ulong Buttons = 0)
{
    // Hardware-confirmed pedal byte order (verified live via the diagnostic
    // Monitor): idx6/idx7/idx8 are CLUTCH/BRAKE/THROTTLE, NOT
    // throttle/brake/clutch as the raw field names/order might suggest.
    // Consumers should use these semantic properties instead of Pedal0/1/2
    // directly. Pedal0/1/2 are kept as-is (raw indices) for compatibility.
    public byte Throttle => Pedal2;  // idx8 (hardware-confirmed)
    public byte Brake => Pedal1;     // idx7
    public byte Clutch => Pedal0;    // idx6
}

/// <summary>
/// Pure decoder for the 12-byte G27 native-mode input report.
/// </summary>
public static class G27ReportParser
{
    /// <summary>Minimum report length required to read idx0..idx8 (steering + all three pedals).</summary>
    public const int MinLength = 9;

    /// <summary>
    /// First byte index (idx9) treated as button/gear bits by <see cref="ExtractButtonBits"/>.
    /// Bytes idx9.. have not been reverse engineered yet (see <see cref="G27RawState.Buttons"/>).
    /// </summary>
    public const int ButtonsStartIndex = 9;

    /// <summary>
    /// Decodes steering (idx4 low byte, idx5 high byte), the three pedal
    /// bytes (idx6/idx7/idx8), and a best-effort button/gear bitmask (any
    /// bytes from <see cref="ButtonsStartIndex"/> onward) from a raw input
    /// report.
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
        ulong buttons = ExtractButtonBits(report, ButtonsStartIndex);
        return new G27RawState(steering, report[6], report[7], report[8], buttons);
    }

    /// <summary>
    /// Packs the bytes of <paramref name="report"/> from <paramref name="startIndex"/>
    /// onward into a little-endian bitmask (byte startIndex -> bits 0..7,
    /// byte startIndex+1 -> bits 8..15, etc.), stopping once 64 bits or the
    /// end of the report is reached. Returns 0 if <paramref name="startIndex"/>
    /// is at or past the end of the report. Pure and side-effect free so it
    /// is independently testable.
    /// </summary>
    public static ulong ExtractButtonBits(byte[] report, int startIndex)
    {
        ArgumentNullException.ThrowIfNull(report);

        ulong bits = 0;
        int bitPos = 0;
        for (int i = startIndex; i >= 0 && i < report.Length && bitPos < 64; i++)
        {
            bits |= (ulong)report[i] << bitPos;
            bitPos += 8;
        }

        return bits;
    }
}
