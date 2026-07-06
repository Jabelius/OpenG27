using OpenG27FFB.App.Logic;
using Xunit;

namespace App.Tests;

public class ForceScalingTests
{
    [Fact]
    public void Zero_percent_maps_to_center_0x80()
        => Assert.Equal(0x80, ForceScaling.SliderToForceByte(0));

    [Fact]
    public void Minus100_percent_maps_to_0x00()
        => Assert.Equal(0x00, ForceScaling.SliderToForceByte(-100));

    [Fact]
    public void Plus100_percent_maps_to_0xFF()
        => Assert.Equal(0xFF, ForceScaling.SliderToForceByte(100));

    [Fact]
    public void Values_are_clamped_beyond_the_documented_range()
    {
        Assert.Equal(0x00, ForceScaling.SliderToForceByte(-500));
        Assert.Equal(0xFF, ForceScaling.SliderToForceByte(500));
    }

    [Fact]
    public void Positive_and_negative_percentages_are_monotonic()
    {
        byte prev = ForceScaling.SliderToForceByte(-100);
        for (int p = -90; p <= 100; p += 10)
        {
            byte cur = ForceScaling.SliderToForceByte(p);
            Assert.True(cur >= prev, $"expected monotonic increase at {p}%");
            prev = cur;
        }
    }
}
