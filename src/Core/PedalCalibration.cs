namespace OpenG27FFB.Core;

/// <summary>
/// Calibration for a single pedal axis: raw report byte captured at rest and
/// at fully pressed. <see cref="Normalize"/> maps a raw byte to [0, 1]
/// regardless of whether the raw scale is inverted (rest &gt; pressed, as on
/// the G27's pedals) or not.
/// </summary>
public sealed record PedalCalibration(int Rest, int Pressed)
{
    /// <summary>Default calibration matching the G27's inverted pedal bytes (rest 0xFF, pressed 0x00).</summary>
    public static PedalCalibration Default { get; } = new(0xFF, 0x00);

    /// <summary>Normalizes <paramref name="raw"/> to 0.0 (at <see cref="Rest"/>) .. 1.0 (at <see cref="Pressed"/>), clamped.</summary>
    public double Normalize(byte raw)
    {
        if (Rest == Pressed)
            return 0.0; // degenerate calibration — avoid divide-by-zero.

        double t = (raw - Rest) / (double)(Pressed - Rest);
        return Math.Clamp(t, 0.0, 1.0);
    }
}
