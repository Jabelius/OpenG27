using OpenG27FFB.App.Logic;
using OpenG27FFB.Core;
using Xunit;

namespace App.Tests;

/// <summary>
/// Covers the pure capture-to-config logic behind the pedal calibration
/// wizard's "Set Rest" and "Done" buttons — i.e. the part of the bug report
/// ("calibrating pedals doesn't persist Rest/Pressed into config") that can
/// be exercised without a running WPF window.
/// </summary>
public class PedalCalibrationCaptureTests
{
    [Fact]
    public void FarthestFromRest_returns_rest_when_tracker_has_no_data()
    {
        var tracker = new RangeTracker();
        Assert.Equal(0xFF, PedalCalibrationCapture.FarthestFromRest(tracker, rest: 0xFF));
    }

    [Fact]
    public void FarthestFromRest_picks_the_min_for_an_inverted_g27_pedal()
    {
        var tracker = new RangeTracker();
        tracker.Add(0xFF); // near rest
        tracker.Add(0x05); // fully pressed
        Assert.Equal(0x05, PedalCalibrationCapture.FarthestFromRest(tracker, rest: 0xFF));
    }

    [Fact]
    public void BuildRestFromCapture_writes_averaged_rest_into_all_three_pedals_preserving_pressed_and_sensitivity()
    {
        var throttlePrev = new PedalCalibration(Rest: 0xFF, Pressed: 0x00, Sensitivity: 1.5);
        var brakePrev = PedalCalibration.Default;
        var clutchPrev = PedalCalibration.Default;

        var throttleAvg = new Averager();
        throttleAvg.Add(0xFE);
        throttleAvg.Add(0xFC); // mean 0xFD (253)
        var brakeAvg = new Averager();
        brakeAvg.Add(0xF0);
        var clutchAvg = new Averager();
        clutchAvg.Add(0xF5);

        var (throttle, brake, clutch) = PedalCalibrationCapture.BuildRestFromCapture(
            throttlePrev, throttleAvg,
            brakePrev, brakeAvg,
            clutchPrev, clutchAvg);

        Assert.Equal(0xFD, throttle.Rest);
        Assert.Equal(0x00, throttle.Pressed); // preserved, untouched by the REST step
        Assert.Equal(1.5, throttle.Sensitivity); // preserved
        Assert.Equal(0xF0, brake.Rest);
        Assert.Equal(0xF5, clutch.Rest);
    }

    [Fact]
    public void BuildFromCapture_writes_captured_pressed_into_all_three_hardware_confirmed_pedals()
    {
        // Throttle=idx8, Brake=idx7, Clutch=idx6 (hardware-confirmed mapping).
        var throttleRest = new PedalCalibration(Rest: 0xFF, Pressed: 0x00);
        var brakeRest = new PedalCalibration(Rest: 0xFF, Pressed: 0x00);
        var clutchRest = new PedalCalibration(Rest: 0xFF, Pressed: 0x00);

        var throttleRange = new RangeTracker();
        throttleRange.Add(0xFF);
        throttleRange.Add(0x03);
        var brakeRange = new RangeTracker();
        brakeRange.Add(0xFE);
        brakeRange.Add(0x10);
        var clutchRange = new RangeTracker();
        clutchRange.Add(0xFD);
        clutchRange.Add(0x20);

        var (throttle, brake, clutch) = PedalCalibrationCapture.BuildFromCapture(
            throttleRest, throttleRange,
            brakeRest, brakeRange,
            clutchRest, clutchRange);

        Assert.Equal(0x03, throttle.Pressed);
        Assert.Equal(0x10, brake.Pressed);
        Assert.Equal(0x20, clutch.Pressed);

        // Rest is untouched by the PRESS step.
        Assert.Equal(0xFF, throttle.Rest);
        Assert.Equal(0xFF, brake.Rest);
        Assert.Equal(0xFF, clutch.Rest);
    }

    [Fact]
    public void BuildFromCapture_end_to_end_produces_a_non_default_calibration_ready_to_persist()
    {
        // Regression test for the reported bug: after "Calibrate Pedals" ->
        // Set Rest -> press pedals -> Done, the resulting calibrations must
        // differ from PedalCalibration.Default (Rest:255, Pressed:0) so that
        // ConfigStore.Save actually persists real captured values instead of
        // silently keeping the defaults.
        var restAvg = new Averager();
        restAvg.Add(0xFE);
        var (restThrottle, restBrake, restClutch) = PedalCalibrationCapture.BuildRestFromCapture(
            PedalCalibration.Default, restAvg,
            PedalCalibration.Default, restAvg,
            PedalCalibration.Default, restAvg);

        var pressRange = new RangeTracker();
        pressRange.Add(0xFE);
        pressRange.Add(0x02);
        var (throttle, brake, clutch) = PedalCalibrationCapture.BuildFromCapture(
            restThrottle, pressRange,
            restBrake, pressRange,
            restClutch, pressRange);

        Assert.NotEqual(PedalCalibration.Default, throttle);
        Assert.NotEqual(PedalCalibration.Default, brake);
        Assert.NotEqual(PedalCalibration.Default, clutch);
        Assert.Equal(0xFE, throttle.Rest);
        Assert.Equal(0x02, throttle.Pressed);
    }
}
