using OpenG27FFB.Core;

namespace OpenG27FFB.App.Logic;

/// <summary>
/// Pure helpers turning the pedal calibration wizard's captured trackers
/// (rest-position <see cref="Averager"/>, full-press <see cref="RangeTracker"/>)
/// into the <see cref="PedalCalibration"/> values that get written into
/// <see cref="DeviceConfig"/> and persisted via <see cref="ConfigStore"/>.
/// Extracted out of <c>MainWindow.xaml.cs</c> so the "did the wizard actually
/// capture the right numbers" logic is unit-testable without any WPF/UI
/// dependency.
/// </summary>
public static class PedalCalibrationCapture
{
    /// <summary>
    /// Of a tracked min/max range, returns whichever endpoint is furthest
    /// from <paramref name="rest"/> — the "fully pressed" extreme regardless
    /// of the pedal's raw polarity. Returns <paramref name="rest"/> itself
    /// (a degenerate, always-zero calibration) if the tracker never saw a
    /// sample, rather than throwing.
    /// </summary>
    public static int FarthestFromRest(RangeTracker tracker, int rest)
    {
        if (!tracker.HasData) return rest;
        int distMin = Math.Abs(tracker.Min - rest);
        int distMax = Math.Abs(tracker.Max - rest);
        return distMax >= distMin ? tracker.Max : tracker.Min;
    }

    /// <summary>
    /// Builds the three "Pressed"-updated <see cref="PedalCalibration"/>
    /// values for the wizard's PRESS step (the "Done" button), given each
    /// pedal's already-captured Rest (from the REST step) and its full-press
    /// <see cref="RangeTracker"/>. Order is Throttle/Brake/Clutch — the
    /// hardware-confirmed idx8/idx7/idx6 mapping (see
    /// <see cref="G27RawState.Throttle"/>/<see cref="G27RawState.Brake"/>/
    /// <see cref="G27RawState.Clutch"/>) — matching the order the wizard
    /// feeds samples in.
    /// </summary>
    public static (PedalCalibration Throttle, PedalCalibration Brake, PedalCalibration Clutch) BuildFromCapture(
        PedalCalibration throttleRest, RangeTracker throttleRange,
        PedalCalibration brakeRest, RangeTracker brakeRange,
        PedalCalibration clutchRest, RangeTracker clutchRange)
    {
        return (
            throttleRest with { Pressed = FarthestFromRest(throttleRange, throttleRest.Rest) },
            brakeRest with { Pressed = FarthestFromRest(brakeRange, brakeRest.Rest) },
            clutchRest with { Pressed = FarthestFromRest(clutchRange, clutchRest.Rest) }
        );
    }

    /// <summary>
    /// Builds the three "Rest"-updated <see cref="PedalCalibration"/> values
    /// for the wizard's REST step (the "Set Rest" button), given each
    /// pedal's rounded rest-averager mean and its previous calibration
    /// (whose Pressed/Sensitivity are preserved). Order is
    /// Throttle/Brake/Clutch, matching <see cref="BuildFromCapture"/>.
    /// </summary>
    public static (PedalCalibration Throttle, PedalCalibration Brake, PedalCalibration Clutch) BuildRestFromCapture(
        PedalCalibration throttlePrevious, Averager throttleRestAverager,
        PedalCalibration brakePrevious, Averager brakeRestAverager,
        PedalCalibration clutchPrevious, Averager clutchRestAverager)
    {
        return (
            throttlePrevious with { Rest = (int)Math.Round(throttleRestAverager.Mean) },
            brakePrevious with { Rest = (int)Math.Round(brakeRestAverager.Mean) },
            clutchPrevious with { Rest = (int)Math.Round(clutchRestAverager.Mean) }
        );
    }
}
