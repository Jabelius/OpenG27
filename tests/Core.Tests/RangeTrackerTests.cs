using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class RangeTrackerTests
{
    [Fact]
    public void HasData_is_false_before_first_add()
    {
        var tracker = new RangeTracker();
        Assert.False(tracker.HasData);
    }

    [Fact]
    public void HasData_is_true_after_first_add()
    {
        var tracker = new RangeTracker();
        tracker.Add(5);
        Assert.True(tracker.HasData);
    }

    [Fact]
    public void Single_sample_sets_min_and_max_to_that_value()
    {
        var tracker = new RangeTracker();
        tracker.Add(42);
        Assert.Equal(42, tracker.Min);
        Assert.Equal(42, tracker.Max);
    }

    [Fact]
    public void Sequence_of_samples_tracks_correct_min_and_max()
    {
        var tracker = new RangeTracker();
        foreach (int sample in new[] { 10, -5, 100, 3, -20, 50 })
            tracker.Add(sample);

        Assert.Equal(-20, tracker.Min);
        Assert.Equal(100, tracker.Max);
    }

    [Fact]
    public void Reset_clears_min_max_and_has_data()
    {
        var tracker = new RangeTracker();
        tracker.Add(10);
        tracker.Add(20);

        tracker.Reset();

        Assert.False(tracker.HasData);
        Assert.Equal(0, tracker.Min);
        Assert.Equal(0, tracker.Max);
    }

    [Fact]
    public void Reset_allows_tracking_a_fresh_range_afterward()
    {
        var tracker = new RangeTracker();
        tracker.Add(10);
        tracker.Add(20);
        tracker.Reset();

        tracker.Add(7);

        Assert.True(tracker.HasData);
        Assert.Equal(7, tracker.Min);
        Assert.Equal(7, tracker.Max);
    }
}
