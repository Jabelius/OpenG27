namespace OpenG27FFB.Core;

/// <summary>
/// Calibration for a single pedal axis: raw report byte captured at rest and
/// at fully pressed, plus a user-adjustable response curve. <see cref="Normalize"/>
/// maps a raw byte to [0, 1] regardless of whether the raw scale is inverted
/// (rest &gt; pressed, as on the G27's pedals) or not.
/// </summary>
/// <param name="Sensitivity">
/// Gamma exponent applied to the linear 0..1 travel fraction: <c>result =
/// pow(linear, Sensitivity)</c>. 1.0 (default) is linear/unchanged.
/// Greater than 1.0 is softer/less sensitive — the pedal needs more travel
/// before the output climbs, which is the fix for G27 pedals that reach
/// 100% electrical signal with only moderate physical travel. Less than 1.0
/// is more sensitive (reaches high output with less travel). Missing from
/// older config JSON deserializes to 1.0 (this parameter's default), since
/// System.Text.Json falls back to a record constructor parameter's default
/// value for any JSON property that isn't present.
/// </param>
public sealed record PedalCalibration(int Rest, int Pressed, double Sensitivity = 1.0)
{
    /// <summary>Default calibration matching the G27's inverted pedal bytes (rest 0xFF, pressed 0x00).</summary>
    public static PedalCalibration Default { get; } = new(0xFF, 0x00);

    /// <summary>
    /// Normalizes <paramref name="raw"/> to 0.0 (at <see cref="Rest"/>) .. 1.0
    /// (at <see cref="Pressed"/>), clamped, then reshapes the result via the
    /// <see cref="Sensitivity"/> curve. The curve is applied after clamping
    /// to [0, 1] so it is only ever exponentiating a valid base, and it
    /// leaves both endpoints (0 and 1) unchanged.
    /// </summary>
    public double Normalize(byte raw)
    {
        if (Rest == Pressed)
            return 0.0; // degenerate calibration — avoid divide-by-zero.

        double t = (raw - Rest) / (double)(Pressed - Rest);
        t = Math.Clamp(t, 0.0, 1.0);

        if (Sensitivity != 1.0)
            t = Math.Pow(t, Sensitivity);

        return t;
    }
}
