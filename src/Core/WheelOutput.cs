namespace OpenG27FFB.Core;

/// <summary>
/// Encodes normalized force into lg4ff HID reports and enforces mandatory
/// safety behavior: clamp to [-1,1], per-call slew-rate limiting, a watchdog
/// that zeroes force if updates stop arriving, and panic/dispose paths that
/// stop effects and ramp back to center rather than snapping (a snap-to-zero
/// can itself feel like a jolt on the wheel).
/// </summary>
public sealed class WheelOutput : IDisposable
{
    private readonly IWheelTransport _transport;
    private readonly WheelOutputOptions _options;
    private readonly Func<long> _clock;

    private double _currentForce; // normalized [-1,1]; 0 = center
    private long _lastUpdateMs;

    /// <param name="transport">Sink for encoded 7-byte lg4ff reports.</param>
    /// <param name="options">Safety/behavior tuning.</param>
    /// <param name="clock">
    /// Millisecond time source used by the watchdog. Injectable so tests can
    /// drive time deterministically instead of sleeping; defaults to
    /// <see cref="Environment.TickCount64"/>.
    /// </param>
    public WheelOutput(IWheelTransport transport, WheelOutputOptions options, Func<long>? clock = null)
    {
        _transport = transport;
        _options = options;
        _clock = clock ?? (() => Environment.TickCount64);
        _lastUpdateMs = _clock();
    }

    public void Init()
    {
        _transport.Write(Lg4ffReports.NativeSwitch());
        _transport.Write(Lg4ffReports.SetRange(_options.DefaultRangeDeg));
        _transport.Write(Lg4ffReports.SpringOff());
    }

    public void SetRange(int deg) => _transport.Write(Lg4ffReports.SetRange(deg));

    /// <summary>
    /// Requests a new torque. Clamped to [-1,1], then slew-limited relative
    /// to the last force so a single call cannot jump by more than
    /// <see cref="WheelOutputOptions.MaxSlewPerTick"/>. Records the update
    /// timestamp for the watchdog.
    /// </summary>
    public void SetForce(double torque)
    {
        double target = ForceMixer.Clamp(torque, -1.0, 1.0);
        _currentForce = StepToward(_currentForce, target);
        _lastUpdateMs = _clock();
        WriteCurrentForce();
    }

    /// <summary>
    /// Called periodically by the engine loop. Re-sends the current force to
    /// keep the device's effect alive; if no <see cref="SetForce"/> update
    /// has arrived within <see cref="WheelOutputOptions.WatchdogMs"/>, forces
    /// (and keeps forcing) the output to center.
    /// </summary>
    public void Tick()
    {
        if (_clock() - _lastUpdateMs > _options.WatchdogMs)
        {
            _currentForce = 0.0;
        }

        WriteCurrentForce();
    }

    /// <summary>Immediately stops all effects and ramps the force back to center.</summary>
    public void Panic()
    {
        _transport.Write(Lg4ffReports.Stop());
        RampToCenter();
    }

    public void Dispose()
    {
        _transport.Write(Lg4ffReports.Stop());
        RampToCenter();
    }

    private void RampToCenter()
    {
        const int maxSteps = 100_000; // guard against pathological slew configs
        for (int i = 0; i < maxSteps && _currentForce != 0.0; i++)
        {
            _currentForce = StepToward(_currentForce, 0.0);
            WriteCurrentForce();
        }

        // Fail-safe: regardless of whether the ramp converged within the step
        // budget, unconditionally force center so Panic()/Dispose() can never
        // leave the wheel applying torque.
        _currentForce = 0.0;
        WriteCurrentForce();
    }

    private double StepToward(double current, double target)
    {
        double delta = ForceMixer.Clamp(target - current, -_options.MaxSlewPerTick, _options.MaxSlewPerTick);
        double next = current + delta;
        // Snap once within one ULP-scale epsilon of the target to avoid
        // asymptotically approaching it forever with a non-divisor slew step.
        return Math.Abs(next - target) < 1e-9 ? target : next;
    }

    private void WriteCurrentForce()
        => _transport.Write(Lg4ffReports.ConstantForce(ForceMixer.ToWheelByte(_currentForce)));
}
