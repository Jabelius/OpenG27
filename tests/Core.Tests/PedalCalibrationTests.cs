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

    [Fact]
    public void Default_sensitivity_is_linear()
    {
        var cal = new PedalCalibration(Rest: 0xFF, Pressed: 0x00);
        Assert.Equal(1.0, cal.Sensitivity);
    }

    [Fact]
    public void Sensitivity_of_one_leaves_normalize_unchanged()
    {
        var linear = new PedalCalibration(Rest: 0xFF, Pressed: 0x00);
        var explicitOne = new PedalCalibration(Rest: 0xFF, Pressed: 0x00, Sensitivity: 1.0);
        Assert.Equal(linear.Normalize(0x80), explicitOne.Normalize(0x80), 6);
    }

    [Fact]
    public void Sensitivity_of_two_squares_mid_travel_output()
    {
        // Rest=0xFF, Pressed=0x01 -> raw 0x80 lands at exactly 0.5 linear.
        var cal = new PedalCalibration(Rest: 0xFF, Pressed: 0x01, Sensitivity: 2.0);
        Assert.Equal(0.25, cal.Normalize(0x80), 3);
    }

    [Fact]
    public void Sensitivity_curve_leaves_rest_endpoint_at_zero()
    {
        var cal = new PedalCalibration(Rest: 0xFF, Pressed: 0x00, Sensitivity: 2.0);
        Assert.Equal(0.0, cal.Normalize(0xFF), 6);
    }

    [Fact]
    public void Sensitivity_curve_leaves_fully_pressed_endpoint_at_one()
    {
        var cal = new PedalCalibration(Rest: 0xFF, Pressed: 0x00, Sensitivity: 2.0);
        Assert.Equal(1.0, cal.Normalize(0x00), 6);
    }

    [Fact]
    public void Missing_sensitivity_in_json_defaults_to_one_linear_back_compat()
    {
        // Simulates an old config.json written before Sensitivity existed.
        string json = """{"Rest":255,"Pressed":0}""";
        var cal = System.Text.Json.JsonSerializer.Deserialize<PedalCalibration>(json);
        Assert.NotNull(cal);
        Assert.Equal(1.0, cal!.Sensitivity);
        Assert.Equal(255, cal.Rest);
        Assert.Equal(0, cal.Pressed);
    }
}
