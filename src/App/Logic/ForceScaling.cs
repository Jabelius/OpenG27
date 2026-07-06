namespace OpenG27FFB.App.Logic;

/// <summary>
/// Maps the FFB test panel's -100..+100 constant-force slider to the lg4ff
/// force byte, where 0x80 (128) is center/no-force. The scale is
/// intentionally asymmetric to exactly hit the documented protocol extremes:
/// 0x00 at -100% and 0xFF at +100% (see Lg4ffReportsTests for the byte
/// values ConstantForce is built from).
/// </summary>
public static class ForceScaling
{
    public static byte SliderToForceByte(int percent)
    {
        percent = Math.Clamp(percent, -100, 100);
        double scaled = percent >= 0
            ? 128.0 + percent / 100.0 * 127.0
            : 128.0 + percent / 100.0 * 128.0;
        return (byte)Math.Clamp((int)Math.Round(scaled), 0, 255);
    }
}
