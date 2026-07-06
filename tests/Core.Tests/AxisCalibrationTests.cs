using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class AxisCalibrationTests
{
    private static readonly AxisCalibration Normal = new(Left: 0x1000, Center: 0x8000, Right: 0xF000);

    [Fact]
    public void Center_normalizes_to_zero()
        => Assert.Equal(0.0, Normal.Normalize(0x8000), 3);

    [Fact]
    public void Left_normalizes_to_negative_one()
        => Assert.Equal(-1.0, Normal.Normalize(0x1000), 3);

    [Fact]
    public void Right_normalizes_to_positive_one()
        => Assert.Equal(1.0, Normal.Normalize(0xF000), 3);

    [Fact]
    public void Halfway_between_center_and_right_is_half()
    {
        ushort raw = (ushort)((0x8000 + 0xF000) / 2);
        Assert.Equal(0.5, Normal.Normalize(raw), 3);
    }

    [Fact]
    public void Beyond_captured_endpoint_is_clamped_not_extrapolated()
        => Assert.Equal(1.0, Normal.Normalize(0xFFFF), 3);

    [Fact]
    public void Deadzone_snaps_small_offsets_from_center_to_zero()
    {
        // 1% of the way from center toward right, deadzone 0.05 (5%) should clip to 0.
        ushort raw = (ushort)(0x8000 + (0xF000 - 0x8000) * 0.01);
        Assert.Equal(0.0, Normal.Normalize(raw, deadzone: 0.05), 3);
    }

    [Fact]
    public void Deadzone_does_not_affect_values_outside_the_zone()
    {
        ushort raw = (ushort)((0x8000 + 0xF000) / 2); // 0.5, well outside a 5% deadzone
        Assert.Equal(0.5, Normal.Normalize(raw, deadzone: 0.05), 3);
    }

    [Fact]
    public void Handles_inverted_axis_where_left_raw_is_greater_than_right_raw()
    {
        var inverted = new AxisCalibration(Left: 0xC000, Center: 0x8000, Right: 0x4000);

        Assert.Equal(-1.0, inverted.Normalize(0xC000), 3);
        Assert.Equal(0.0, inverted.Normalize(0x8000), 3);
        Assert.Equal(1.0, inverted.Normalize(0x4000), 3);
    }
}
