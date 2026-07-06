namespace OpenG27FFB.Core;

/// <summary>
/// Accumulates a running mean of integer samples. Used by the timed
/// auto-range calibration wizard to average steering/pedal raw values while
/// the user holds a control at rest/center, producing a stable capture
/// instead of relying on a single noisy sample.
/// </summary>
public sealed class Averager
{
    private long _sum;

    /// <summary>Number of samples added so far.</summary>
    public int Count { get; private set; }

    /// <summary>True once at least one sample has been added.</summary>
    public bool HasData => Count > 0;

    /// <summary>Mean of all samples added so far, or 0.0 if none have been added.</summary>
    public double Mean => Count == 0 ? 0.0 : (double)_sum / Count;

    /// <summary>Records a sample.</summary>
    public void Add(int sample)
    {
        _sum += sample;
        Count++;
    }

    /// <summary>Clears all recorded samples back to the initial (no-data) state.</summary>
    public void Reset()
    {
        _sum = 0;
        Count = 0;
    }
}
