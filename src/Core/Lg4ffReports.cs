namespace OpenG27FFB.Core;

/// <summary>
/// Pure builders for lg4ff (Logitech G27) HID output-report command bytes,
/// verified against berarma/new-lg4ff hid-lg4ff.c. Each builder returns the
/// 7 command bytes; the report-id byte (0x00) is prepended separately by the
/// IWheelTransport implementation.
/// </summary>
public static class Lg4ffReports
{
    /// <summary>Constant force (download + play, single wheel axis). 0x80 = no force.</summary>
    public static byte[] ConstantForce(byte force) =>
        new byte[] { 0x11, 0x08, force, 0x80, 0x00, 0x00, 0x00 };

    /// <summary>Stop all effects.</summary>
    public static byte[] Stop() =>
        new byte[] { 0xF3, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };

    /// <summary>Set rotation range in degrees (G25/G27), e.g. 900 -> {0xF8,0x81,0x84,0x03,0,0,0}.</summary>
    public static byte[] SetRange(int deg) =>
        new byte[] { 0xF8, 0x81, (byte)(deg & 0xFF), (byte)((deg >> 8) & 0xFF), 0x00, 0x00, 0x00 };

    /// <summary>Native-mode switch (G27). Device performs a USB reset — caller must reopen.</summary>
    public static byte[] NativeSwitch() =>
        new byte[] { 0xF8, 0x09, 0x04, 0x01, 0x00, 0x00, 0x00 };

    /// <summary>
    /// Autocenter spring is a two-report protocol: first set the strength
    /// (slope/clip) with <see cref="SpringSet"/>, then enable it with
    /// <see cref="SpringEnable"/>. Both reports must be sent, in that order,
    /// for the spring to take effect on the wheel.
    /// </summary>
    public static byte[] SpringSet(byte slope, byte clip) =>
        new byte[] { 0xFE, 0x0D, slope, slope, clip, 0x00, 0x00 };

    /// <summary>Enable autocenter (send after <see cref="SpringSet"/>).</summary>
    public static byte[] SpringEnable() =>
        new byte[] { 0x14, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };

    /// <summary>Disable autocenter.</summary>
    public static byte[] SpringOff() =>
        new byte[] { 0xF5, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };

    /// <summary>
    /// Damper effect (slot 1, effect type 0x0C), symmetric coefficient on both
    /// sides, sign 0, with a saturation/clip value. NOTE: this opcode layout
    /// is derived from the lg4ff protocol (berarma/new-lg4ff hid-lg4ff.c) by
    /// analogy with the other slot-1 effect reports above and has not yet
    /// been verified against real G27 hardware.
    /// </summary>
    /// <param name="coeff">Damper coefficient, 4-bit (0..15); values above 15 are clamped to 15.</param>
    /// <param name="clip">Saturation/clip value.</param>
    public static byte[] Damper(byte coeff, byte clip)
    {
        byte c = Math.Min(coeff, (byte)15);
        return new byte[] { 0x21, 0x0C, c, 0x00, c, 0x00, clip };
    }

    /// <summary>Stop the damper effect (slot 1).</summary>
    public static byte[] DamperOff() =>
        new byte[] { 0x23, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
}
