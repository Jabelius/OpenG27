namespace OpenG27FFB.App.Logic;

/// <summary>
/// Tentative decode of the G27 steering axis: a 16-bit little-endian value
/// spread across two raw report bytes (idx4 = low byte, idx5 = high byte
/// per the current best-effort layout), centered around 0x8000.
/// UNCERTAIN — this exists to be confirmed/corrected against the live raw
/// bytes shown in the monitor.
/// </summary>
public static class SteeringScaling
{
    private const double Center = 32768.0; // 0x8000

    /// <summary>
    /// Combines the low/high bytes into a 0..65535 raw value and rescales it
    /// to a centered -1.0 (full left) .. +1.0 (full right) range, 0.0 = center.
    /// </summary>
    public static double ToCentered(byte low, byte high)
    {
        int raw = low | (high << 8);
        double centered = (raw - Center) / Center;
        return Math.Clamp(centered, -1.0, 1.0);
    }
}
