namespace OpenG27FFB.App.Logic;

/// <summary>
/// Tentative decode of a G27 pedal axis byte: rest position is 0xFF, fully
/// pressed is 0x00. UNCERTAIN — exists to be confirmed against live raw
/// bytes in the monitor.
/// </summary>
public static class PedalScaling
{
    /// <summary>Returns 0.0 (released) .. 1.0 (fully pressed).</summary>
    public static double ToPressedFraction(byte raw) => (255 - raw) / 255.0;
}
