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

    /// <summary>
    /// Friction effect (slot 1, effect type 0x0E), symmetric coefficient on
    /// both sides, sign bits 0 (positive), with a saturation/clip value.
    /// Verified against berarma/new-lg4ff hid-lg4ff.c's <c>FF_FRICTION</c>
    /// case in <c>lg4ff_update_slot</c>: <c>current_cmd[1] = 0x0e</c>,
    /// <c>current_cmd[2/3] = SCALE_COEFF(k1/k2, 8)</c> (a FULL BYTE, unlike
    /// <see cref="Damper"/>'s 4-bit nibble), <c>current_cmd[4] =
    /// SCALE_VALUE_U16(clip, 8)</c>, <c>current_cmd[5] = (s2&lt;&lt;4)+s1</c>
    /// (0 here since both coefficients are symmetric/positive). The G27's
    /// entry in that driver's <c>lg4ff_devices</c> table carries
    /// <c>LG4FF_CAP_FRICTION</c>, confirming real hardware support.
    /// </summary>
    /// <param name="coeff">Friction coefficient, full byte (0..255) — note this is NOT clamped to 15 like <see cref="Damper"/>'s nibble.</param>
    /// <param name="clip">Saturation/clip value.</param>
    public static byte[] Friction(byte coeff, byte clip) =>
        new byte[] { 0x21, 0x0E, coeff, coeff, clip, 0x00, 0x00 };

    /// <summary>
    /// Stop the friction effect (slot 1). Identical wire bytes to
    /// <see cref="DamperOff"/> — both effects share slot 1, and the lg4ff
    /// "stop slot" command (cmd_op 3) zeroes the whole command regardless of
    /// which effect type was last loaded into that slot.
    /// </summary>
    public static byte[] FrictionOff() =>
        new byte[] { 0x23, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };

    /// <summary>
    /// RPM/shift LEDs — the row of 5 rev LEDs above the G27's wheel badge.
    /// Verified against berarma/new-lg4ff hid-lg4ff.c's <c>lg4ff_set_leds</c>:
    /// report <c>{0xF8, 0x12, leds, 0, 0, 0, 0}</c>, where <paramref name="leds"/>
    /// is a 5-bit mask (bit0..bit4 = LED nearest-center .. outermost) fed
    /// straight to the wheel — the driver's own Linux LED-class integration
    /// lets each bit be toggled independently. <see cref="LedBarForPercent"/>
    /// reproduces the CUMULATIVE bar convention the driver itself uses for
    /// its FFB-reactive LED code (0/1/3/7/15/31 lit at 0/7.5/25/50/75/90/100%).
    /// </summary>
    public static byte[] SetLeds(byte leds) =>
        new byte[] { 0xF8, 0x12, leds, 0x00, 0x00, 0x00, 0x00 };

    /// <summary>All rev LEDs off.</summary>
    public static byte[] LedsOff() => SetLeds(0x00);

    /// <summary>
    /// Maps a 0..100 "RPM" percentage to the cumulative 5-bit LED bar mask
    /// lg4ff's own FFB-reactive LED code uses (see hid-lg4ff.c's
    /// <c>leds_level</c> thresholds in <c>lg4ff_play</c>: &lt;7.5%=0, &lt;25%=1,
    /// &lt;50%=3, &lt;75%=7, &lt;90%=15, otherwise 31), so a manual test slider
    /// reproduces the wheel's native shift-light bar exactly rather than an
    /// invented scheme.
    /// </summary>
    public static byte LedBarForPercent(int percent)
    {
        if (percent < 7.5) return 0b00000;
        if (percent < 25) return 0b00001;
        if (percent < 50) return 0b00011;
        if (percent < 75) return 0b00111;
        if (percent < 90) return 0b01111;
        return 0b11111;
    }
}
