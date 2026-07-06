using OpenG27FFB.Core;
using Xunit;

public class ForceMixerTests
{
    [Theory]
    [InlineData(0.0, 0x80)]
    [InlineData(1.0, 0xFF)]
    [InlineData(-1.0, 0x01)]   // 0x80 - 0x7F
    public void ToWheelByte_maps_torque(double t, int expected)
        => Assert.Equal((byte)expected, ForceMixer.ToWheelByte(t));

    [Fact]
    public void ToWheelByte_clamps_out_of_range()
    {
        Assert.Equal((byte)0xFF, ForceMixer.ToWheelByte(2.0));
        // -2.0 clamps to -1.0 -> 0x80 - 0x7F = 0x01 (matches ToWheelByte_maps_torque(-1.0, 0x01)).
        Assert.Equal((byte)0x01, ForceMixer.ToWheelByte(-2.0));
    }

    [Fact]
    public void Resolve_applies_master_gain_and_clamps()
    {
        var f = new ForceFrame(Constant: 0.5, Spring: 0, Damper: 0, Transient: 0.8);
        // 0.5 + 0.8 = 1.3 * 1.0 = 1.3 -> clamped to [-1,1] -> 1.0
        Assert.Equal(1.0, ForceMixer.Resolve(f, 1.0), 3);
    }
}
