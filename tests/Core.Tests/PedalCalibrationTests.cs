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

    [Fact]
    public void Default_deadzone_is_zero()
    {
        var cal = new PedalCalibration(Rest: 0xFF, Pressed: 0x00);
        Assert.Equal(0.0, cal.Deadzone);
    }

    [Fact]
    public void Deadzone_of_zero_leaves_normalize_unchanged()
    {
        var linear = new PedalCalibration(Rest: 0xFF, Pressed: 0x00);
        var explicitZero = new PedalCalibration(Rest: 0xFF, Pressed: 0x00, Deadzone: 0.0);
        Assert.Equal(linear.Normalize(0x80), explicitZero.Normalize(0x80), 6);
    }

    [Fact]
    public void Travel_within_deadzone_reads_as_zero()
    {
        // Rest=0x00, Pressed=0xFF -> raw 0x0C is ~4.7% travel, inside a 10% deadzone.
        var cal = new PedalCalibration(Rest: 0x00, Pressed: 0xFF, Deadzone: 0.10);
        Assert.Equal(0.0, cal.Normalize(0x0C), 3);
    }

    [Fact]
    public void Travel_at_deadzone_boundary_reads_as_zero()
    {
        var cal = new PedalCalibration(Rest: 0x00, Pressed: 0xFF, Deadzone: 0.10);
        // Floor (not round) so the quantized raw byte's travel fraction is
        // guaranteed to land at-or-below the 0.10 deadzone, not fractionally
        // above it due to byte quantization.
        byte rawAtBoundary = (byte)Math.Floor(0.10 * 0xFF);
        Assert.Equal(0.0, cal.Normalize(rawAtBoundary), 3);
    }

    [Fact]
    public void Deadzone_rescales_remaining_travel_to_reach_one_at_pressed()
    {
        var cal = new PedalCalibration(Rest: 0x00, Pressed: 0xFF, Deadzone: 0.10);
        Assert.Equal(1.0, cal.Normalize(0xFF), 3);
    }

    [Fact]
    public void Deadzone_rescales_midpoint_of_remaining_travel_to_half()
    {
        // Deadzone 0.20 -> usable range is [0.20, 1.0]; the raw value halfway
        // through that usable range should normalize to ~0.5.
        var cal = new PedalCalibration(Rest: 0x00, Pressed: 0xFF, Deadzone: 0.20);
        byte rawAtUsableMidpoint = (byte)Math.Round((0.20 + (1.0 - 0.20) / 2.0) * 0xFF);
        Assert.Equal(0.5, cal.Normalize(rawAtUsableMidpoint), 2);
    }

    [Fact]
    public void Deadzone_applies_before_sensitivity_curve()
    {
        // Deadzone first rescales [0.5,1.0] travel to [0,1], then sensitivity
        // 2.0 squares it: raw at the usable-range midpoint should land at 0.25.
        var cal = new PedalCalibration(Rest: 0x00, Pressed: 0xFF, Sensitivity: 2.0, Deadzone: 0.50);
        byte rawAtUsableMidpoint = (byte)Math.Round(0.75 * 0xFF);
        Assert.Equal(0.25, cal.Normalize(rawAtUsableMidpoint), 2);
    }

    [Fact]
    public void Missing_deadzone_in_json_defaults_to_zero_back_compat()
    {
        // Simulates an old config.json written before Deadzone existed.
        string json = """{"Rest":255,"Pressed":0,"Sensitivity":1.5}""";
        var cal = System.Text.Json.JsonSerializer.Deserialize<PedalCalibration>(json);
        Assert.NotNull(cal);
        Assert.Equal(0.0, cal!.Deadzone);
        Assert.Equal(1.5, cal.Sensitivity);
    }
}
