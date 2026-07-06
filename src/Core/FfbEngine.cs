using System.Runtime.InteropServices;

namespace OpenG27FFB.Core;

/// <summary>
/// Drives the force-feedback run loop: each tick, pulls a <see cref="ForceFrame"/>
/// from the active <see cref="IFfbSource"/> (if any), resolves it to a single
/// torque via <see cref="ForceMixer.Resolve"/>, hands it to <see cref="WheelOutput"/>,
/// and calls <see cref="WheelOutput.Tick"/> so the safety watchdog/slew-limiter
/// keep running even when no new frame is available.
/// </summary>
public sealed class FfbEngine
{
    private const int TargetHz = 150;
    private const int TickIntervalMs = 1000 / TargetHz; // ~6ms

    private readonly WheelOutput _wheelOutput;
    private volatile IFfbSource? _source;
    private Thread? _thread;

    // 0 = stopped, 1 = running. Interlocked.CompareExchange makes the
    // check-then-set in Start() atomic, so a second concurrent Start() call
    // can never race its way into spinning up a duplicate loop thread.
    private int _runningFlag;

    /// <summary>Overall gain applied to every resolved frame; 1.0 = unity.</summary>
    public double MasterGain { get; set; } = 1.0;

    public FfbEngine(WheelOutput wheelOutput)
    {
        _wheelOutput = wheelOutput ?? throw new ArgumentNullException(nameof(wheelOutput));
    }

    public void SetSource(IFfbSource source) => _source = source;

    /// <summary>
    /// Starts the source (if set) and launches a dedicated, above-normal-priority
    /// background thread that pumps the loop at ~150 Hz. No-op if already running.
    /// </summary>
    public void Start()
    {
        if (Interlocked.CompareExchange(ref _runningFlag, 1, 0) != 0)
        {
            // Already running -- no-op.
            return;
        }

        _source?.Start();
        _thread = new Thread(RunLoop)
        {
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
            Name = "FfbEngine",
        };
        _thread.Start();
    }

    /// <summary>
    /// Halts the run loop and joins its thread (if one is running), stops the
    /// source, then panics the wheel output (stop effects + guaranteed-converge
    /// ramp to center) so it never ends a session applying torque -- even if
    /// <see cref="Start"/> was never called, and even under a realistic small
    /// slew rate where a single SetForce(0) call could not have zeroed it.
    /// </summary>
    public void Stop()
    {
        Interlocked.Exchange(ref _runningFlag, 0);
        _thread?.Join();
        _thread = null;
        _source?.Stop();
        _wheelOutput.Panic();
    }

    private void RunLoop()
    {
        // Default Windows timer resolution (~15.6ms) would throttle
        // Thread.Sleep(TickIntervalMs) to ~64Hz instead of the targeted
        // ~150Hz. Raise it for the lifetime of this loop thread only.
        _ = NativeMethods.timeBeginPeriod(1);
        try
        {
            while (Volatile.Read(ref _runningFlag) == 1)
            {
                PumpOnce();
                Thread.Sleep(TickIntervalMs);
            }
        }
        finally
        {
            _ = NativeMethods.timeEndPeriod(1);
        }
    }

    /// <summary>
    /// Performs exactly one loop iteration: pull a frame from the source (if
    /// set and it has one), resolve + apply it, then tick the wheel output.
    /// Internal (see <c>InternalsVisibleTo</c> on this assembly) so tests can
    /// drive the engine deterministically without the real thread or sleeps.
    /// </summary>
    internal void PumpOnce()
    {
        var source = _source;
        if (source is not null && source.TryGetFrame(out var frame))
        {
            double torque = ForceMixer.Resolve(frame, MasterGain);
            _wheelOutput.SetForce(torque);
        }

        _wheelOutput.Tick();
    }

    private static class NativeMethods
    {
        [DllImport("winmm.dll", ExactSpelling = true)]
        public static extern uint timeBeginPeriod(uint uPeriod);

        [DllImport("winmm.dll", ExactSpelling = true)]
        public static extern uint timeEndPeriod(uint uPeriod);
    }
}
