namespace OpenG27FFB.Core;

/// <summary>
/// Tracks the min/max of a stream of integer samples. Used by the timed
/// auto-range calibration wizard to record the extremes a control (steering
/// or a pedal) passes through while the user sweeps it during a timed
/// capture phase.
/// </summary>
public sealed class RangeTracker
{
    /// <summary>True once at least one sample has been added.</summary>
    public bool HasData { get; private set; }

    /// <summary>Smallest sample seen so far, or 0 if <see cref="HasData"/> is false.</summary>
    public int Min { get; private set; }

    /// <summary>Largest sample seen so far, or 0 if <see cref="HasData"/> is false.</summary>
    public int Max { get; private set; }

    /// <summary>Records a sample, widening <see cref="Min"/>/<see cref="Max"/> as needed.</summary>
    public void Add(int sample)
    {
        if (!HasData)
        {
            Min = sample;
            Max = sample;
            HasData = true;
            return;
        }

        if (sample < Min) Min = sample;
        if (sample > Max) Max = sample;
    }

    /// <summary>Clears all recorded samples back to the initial (no-data) state.</summary>
    public void Reset()
    {
        HasData = false;
        Min = 0;
        Max = 0;
    }
}
