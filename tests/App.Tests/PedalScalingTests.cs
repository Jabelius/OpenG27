using OpenG27FFB.App.Logic;
using Xunit;

namespace App.Tests;

public class PedalScalingTests
{
    [Fact]
    public void Rest_position_0xFF_is_fully_released()
        => Assert.Equal(0.0, PedalScaling.ToPressedFraction(0xFF), 3);

    [Fact]
    public void Zero_byte_is_fully_pressed()
        => Assert.Equal(1.0, PedalScaling.ToPressedFraction(0x00), 3);

    [Fact]
    public void Halfway_byte_is_approximately_half_pressed()
        => Assert.Equal(0.5, PedalScaling.ToPressedFraction(0x7F), 1);
}
