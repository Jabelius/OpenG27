using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class VJoyAxisMappingTests
{
    [Theory]
    [InlineData(-1.0, 1)]
    [InlineData(0.0, 16384)]
    [InlineData(1.0, 32767)]
    public void MapSteering_maps_known_points(double steer, int expected)
    {
        Assert.Equal(expected, VJoyAxisMapping.MapSteering(steer));
    }

    [Fact]
    public void MapSteering_center_is_16384()
    {
        Assert.Equal(16384, VJoyAxisMapping.MapSteering(0.0));
    }

    [Fact]
    public void MapSteering_clamps_below_minus_one()
    {
        Assert.Equal(1, VJoyAxisMapping.MapSteering(-1.5));
    }

    [Fact]
    public void MapSteering_clamps_above_one()
    {
        Assert.Equal(32768, VJoyAxisMapping.MapSteering(1.5));
    }

    [Fact]
    public void MapSteering_never_returns_a_value_outside_the_valid_vjoy_range()
    {
        for (double s = -1.0; s <= 1.0; s += 0.01)
        {
            int mapped = VJoyAxisMapping.MapSteering(s);
            Assert.InRange(mapped, 1, 32768);
        }
    }

    [Theory]
    [InlineData(0.0, 1)]
    [InlineData(1.0, 32768)]
    public void MapPedal_maps_known_points(double pedal, int expected)
    {
        Assert.Equal(expected, VJoyAxisMapping.MapPedal(pedal));
    }

    [Fact]
    public void MapPedal_half_pressed_is_roughly_midrange()
    {
        int mapped = VJoyAxisMapping.MapPedal(0.5);
        Assert.InRange(mapped, 16000, 16800);
    }

    [Fact]
    public void MapPedal_clamps_below_zero()
    {
        Assert.Equal(1, VJoyAxisMapping.MapPedal(-0.5));
    }

    [Fact]
    public void MapPedal_clamps_above_one()
    {
        Assert.Equal(32768, VJoyAxisMapping.MapPedal(1.5));
    }

    [Fact]
    public void MapPedal_never_returns_a_value_outside_the_valid_vjoy_range()
    {
        for (double p = 0.0; p <= 1.0; p += 0.01)
        {
            int mapped = VJoyAxisMapping.MapPedal(p);
            Assert.InRange(mapped, 1, 32768);
        }
    }
}
