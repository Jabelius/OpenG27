namespace OpenG27FFB.Core;

/// <summary>
/// Calibration for a centered axis (the G27 steering wheel): raw report
/// values captured for full-left, center and full-right. <see cref="Normalize"/>
/// maps a raw 16-bit reading to [-1, +1] using two independent linear
/// segments (left..center and center..right), so left/right need not be
/// equidistant from center and either side may run in either numeric
/// direction (i.e. <see cref="Left"/> &gt; <see cref="Right"/> — an inverted
/// axis — is handled the same as the normal case).
/// </summary>
public sealed record AxisCalibration(int Left, int Center, int Right)
{
    /// <summary>Default calibration assuming a full 16-bit range centered at 0x8000.</summary>
    public static AxisCalibration Default { get; } = new(0, 0x8000, 0xFFFF);

    /// <summary>
    /// Normalizes <paramref name="raw"/> to [-1, +1], 0 = center, using this
    /// calibration's captured Left/Center/Right raw values. Values beyond a
    /// captured endpoint are clamped rather than extrapolated.
    /// </summary>
    /// <param name="raw">Raw steering value straight from <see cref="G27ReportParser.Parse"/>.</param>
    /// <param name="deadzone">
    /// Half-width, in normalized units (0..1), of a zone around center that
    /// snaps to exactly 0.0. Defaults to 0 (no deadzone).
    /// </param>
    public double Normalize(ushort raw, double deadzone = 0.0)
    {
        double diff = raw - Center;
        double towardRight = Right - Center;
        double towardLeft = Left - Center;

        double t;
        if (towardRight != 0 && Math.Sign(diff) == Math.Sign(towardRight))
        {
            // Moving from center toward the right endpoint: +1 at Right.
            t = diff / towardRight;
        }
        else if (towardLeft != 0 && Math.Sign(diff) == Math.Sign(towardLeft))
        {
            // Moving from center toward the left endpoint: -1 at Left.
            t = -diff / towardLeft;
        }
        else
        {
            t = 0.0;
        }

        t = Math.Clamp(t, -1.0, 1.0);

        if (Math.Abs(t) <= deadzone)
            t = 0.0;

        return t;
    }
}
