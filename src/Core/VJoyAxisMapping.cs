namespace OpenG27FFB.Core;

/// <summary>
/// Pure helpers mapping this app's normalized axis values ([-1,+1] steering,
/// [0,1] pedals) to vJoy's native axis integer range (1..32768, center
/// 16384). No I/O, no vJoy SDK dependency — kept in Core so it is trivially
/// unit-testable without a vJoy install.
/// </summary>
public static class VJoyAxisMapping
{
    /// <summary>Minimum valid vJoy axis value.</summary>
    public const int MinValue = 1;

    /// <summary>Maximum valid vJoy axis value.</summary>
    public const int MaxValue = 32768;

    /// <summary>vJoy axis value corresponding to a centered steering axis.</summary>
    public const int Center = 16384;

    /// <summary>
    /// Maps a normalized steering value in [-1, +1] (0 = center) to a vJoy
    /// axis value in [1, 32768], clamping out-of-range input rather than
    /// extrapolating.
    /// </summary>
    public static int MapSteering(double steer)
    {
        double raw = Center + steer * 16383.0;
        return Clamp((int)Math.Round(raw, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Maps a normalized pedal value in [0, 1] (0 = released, 1 = fully
    /// pressed) to a vJoy axis value in [1, 32768], clamping out-of-range
    /// input rather than extrapolating.
    /// </summary>
    public static int MapPedal(double pedal)
    {
        double raw = 1.0 + pedal * 32767.0;
        return Clamp((int)Math.Round(raw, MidpointRounding.AwayFromZero));
    }

    private static int Clamp(int value) => Math.Clamp(value, MinValue, MaxValue);
}
