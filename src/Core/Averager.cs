namespace OpenG27FFB.Core;

/// <summary>
/// Accumulates a mean of integer samples. Used by the self-paced calibration
/// wizard to average steering/pedal raw values while the user holds a
/// control at rest/center, producing a stable capture instead of relying on
/// a single noisy sample.
/// </summary>
/// <remarks>
/// By default (<c>maxSamples: null</c>) this accumulates a plain cumulative
/// mean over every sample ever added. When <paramref name="maxSamples"/> is
/// given, it instead behaves as a rolling/moving average over only the most
/// recent <paramref name="maxSamples"/> samples — useful in a self-paced
/// (untimed) flow where the user may sit in a "hold still" step for an
/// arbitrary length of time before capturing: a plain cumulative mean could
/// be dragged off by earlier motion, while a rolling window reflects only
/// recent, presumably-settled samples.
/// </remarks>
public sealed class Averager
{
    private readonly int? _maxSamples;
    private readonly Queue<int> _window = new();
    private long _sum;

    public Averager(int? maxSamples = null)
    {
        if (maxSamples is <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxSamples), "maxSamples must be positive when specified.");
        _maxSamples = maxSamples;
    }

    /// <summary>Number of samples currently contributing to <see cref="Mean"/> (bounded by maxSamples, if set).</summary>
    public int Count { get; private set; }

    /// <summary>True once at least one sample has been added.</summary>
    public bool HasData => Count > 0;

    /// <summary>Mean of the contributing samples, or 0.0 if none have been added.</summary>
    public double Mean => Count == 0 ? 0.0 : (double)_sum / Count;

    /// <summary>Records a sample, evicting the oldest once more than maxSamples have been added (if set).</summary>
    public void Add(int sample)
    {
        _sum += sample;
        Count++;

        if (_maxSamples is { } max)
        {
            _window.Enqueue(sample);
            if (_window.Count > max)
            {
                _sum -= _window.Dequeue();
                Count--;
            }
        }
    }

    /// <summary>Clears all recorded samples back to the initial (no-data) state.</summary>
    public void Reset()
    {
        _sum = 0;
        Count = 0;
        _window.Clear();
    }
}
