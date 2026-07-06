using OpenG27FFB.App.Logic;
using Xunit;

namespace App.Tests;

public class SteeringScalingTests
{
    [Fact]
    public void Center_value_0x8000_is_zero()
    {
        // low=0x00, high=0x80 -> raw 0x8000 = 32768
        double result = SteeringScaling.ToCentered(0x00, 0x80);
        Assert.Equal(0.0, result, 3);
    }

    [Fact]
    public void Minimum_value_0x0000_is_negative_one()
    {
        double result = SteeringScaling.ToCentered(0x00, 0x00);
        Assert.Equal(-1.0, result, 3);
    }

    [Fact]
    public void Maximum_value_0xFFFF_is_approximately_positive_one()
    {
        double result = SteeringScaling.ToCentered(0xFF, 0xFF);
        Assert.InRange(result, 0.99, 1.0);
    }

    [Fact]
    public void Quarter_range_below_center_is_negative_half()
    {
        // raw = 0x4000 = 16384 -> (16384-32768)/32768 = -0.5
        double result = SteeringScaling.ToCentered(0x00, 0x40);
        Assert.Equal(-0.5, result, 3);
    }

    [Fact]
    public void Byte_order_is_little_endian_low_then_high()
    {
        // low=0xFF, high=0x00 -> raw = 0x00FF = 255, well below center.
        double lowOnly = SteeringScaling.ToCentered(0xFF, 0x00);
        // low=0x00, high=0xFF -> raw = 0xFF00 = 65280, well above center.
        double highOnly = SteeringScaling.ToCentered(0x00, 0xFF);
        Assert.True(lowOnly < 0);
        Assert.True(highOnly > 0);
    }
}
