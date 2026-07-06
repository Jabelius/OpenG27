namespace OpenG27FFB.Core;

public static class ForceMixer
{
    public static double Clamp(double v, double lo, double hi) => v < lo ? lo : (v > hi ? hi : v);

    // Sum constant + transient, apply master gain, clamp to [-1,1].
    public static double Resolve(ForceFrame f, double masterGain)
        => Clamp((f.Constant + f.Transient) * masterGain, -1.0, 1.0);

    public static byte ToWheelByte(double torque)
    {
        int v = (int)Math.Round(0x80 + Clamp(torque, -1.0, 1.0) * 0x7F);
        return (byte)Clamp(v, 0x00, 0xFF);
    }
}
