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
    private IFfbSource? _source;
    private Thread? _thread;
    private volatile bool _running;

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
        if (_running)
        {
            return;
        }

        _source?.Start();
        _running = true;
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
    /// source, then forces the wheel back to center so it never ends a session
    /// applying torque -- even if <see cref="Start"/> was never called.
    /// </summary>
    public void Stop()
    {
        _running = false;
        _thread?.Join();
        _thread = null;
        _source?.Stop();
        _wheelOutput.SetForce(0.0);
        _wheelOutput.Tick();
    }

    private void RunLoop()
    {
        while (_running)
        {
            PumpOnce();
            Thread.Sleep(TickIntervalMs);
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
        if (_source is not null && _source.TryGetFrame(out var frame))
        {
            double torque = ForceMixer.Resolve(frame, MasterGain);
            _wheelOutput.SetForce(torque);
        }

        _wheelOutput.Tick();
    }
}
