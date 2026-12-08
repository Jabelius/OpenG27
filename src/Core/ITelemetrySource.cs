namespace OpenG27.Core;

/// <summary>
/// A running game-telemetry feed (UDP for Wreckfest 2, shared memory for
/// iRacing) decoded into <see cref="Wf2Telemetry"/> frames. Events are raised
/// on the source's background thread; callers marshal to their UI thread.
/// </summary>
public interface ITelemetrySource : IDisposable
{
    /// <summary>Raised for every decoded telemetry frame.</summary>
    event Action<Wf2Telemetry>? MainReceived;

    /// <summary>Human-readable status/lifecycle messages.</summary>
    event Action<string>? StatusChanged;

    /// <summary>True while the source is started and able to receive.</summary>
    bool IsRunning { get; }

    /// <summary>Total raw updates seen (datagrams / sim ticks).</summary>
    long PacketCount { get; }

    /// <summary>Total frames decoded and raised via <see cref="MainReceived"/>.</summary>
    long MainPacketCount { get; }

    void Start();
    void Stop();

    /// <summary>
    /// Raw snapshots for a bug-report recording (file name → bytes). Limited to
    /// what the decoder reads, so no driver names or file paths leak into a
    /// dump users attach publicly.
    /// </summary>
    IReadOnlyDictionary<string, byte[]> CaptureRaw();
}
