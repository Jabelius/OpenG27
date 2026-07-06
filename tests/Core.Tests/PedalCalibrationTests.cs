using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class PedalCalibrationTests
{
    [Fact]
    public void Rest_normalizes_to_zero_normal_orientation()
    {
        var cal = new PedalCalibration(Rest: 0x00, Pressed: 0xFF);
        Assert.Equal(0.0, cal.Normalize(0x00), 3);
    }

    [Fact]
    public void Pressed_normalizes_to_one_normal_orientation()
    {
        var cal = new PedalCalibration(Rest: 0x00, Pressed: 0xFF);
        Assert.Equal(1.0, cal.Normalize(0xFF), 3);
    }

    [Fact]
    public void Rest_normalizes_to_zero_inverted_g27_orientation()
    {
        var cal = new PedalCalibration(Rest: 0xFF, Pressed: 0x00);
        Assert.Equal(0.0, cal.Normalize(0xFF), 3);
    }

    [Fact]
    public void Pressed_normalizes_to_one_inverted_g27_orientation()
    {
        var cal = new PedalCalibration(Rest: 0xFF, Pressed: 0x00);
        Assert.Equal(1.0, cal.Normalize(0x00), 3);
    }

    [Fact]
    public void Halfway_inverted_is_approximately_half()
    {
        var cal = new PedalCalibration(Rest: 0xFF, Pressed: 0x00);
        Assert.Equal(0.5, cal.Normalize(0x80), 2);
    }

    [Fact]
    public void Out_of_range_raw_is_clamped_to_0_1()
    {
        var cal = new PedalCalibration(Rest: 0x80, Pressed: 0x00);
        Assert.Equal(0.0, cal.Normalize(0xFF), 3); // beyond rest
    }

    [Fact]
    public void Degenerate_calibration_rest_equals_pressed_returns_zero_without_throwing()
    {
        var cal = new PedalCalibration(Rest: 0x80, Pressed: 0x80);
        Assert.Equal(0.0, cal.Normalize(0x00), 3);
        Assert.Equal(0.0, cal.Normalize(0xFF), 3);
    }
}
