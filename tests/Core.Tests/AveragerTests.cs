using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class AveragerTests
{
    [Fact]
    public void HasData_is_false_before_first_add()
    {
        var averager = new Averager();
        Assert.False(averager.HasData);
    }

    [Fact]
    public void Mean_of_single_sample_is_that_sample()
    {
        var averager = new Averager();
        averager.Add(10);
        Assert.Equal(10.0, averager.Mean, 3);
    }

    [Fact]
    public void Mean_of_sequence_is_correct()
    {
        var averager = new Averager();
        foreach (int sample in new[] { 1, 2, 3, 4, 5 })
            averager.Add(sample);

        Assert.Equal(3.0, averager.Mean, 3);
    }

    [Fact]
    public void Mean_with_no_data_is_zero()
    {
        var averager = new Averager();
        Assert.Equal(0.0, averager.Mean, 3);
    }

    [Fact]
    public void Reset_clears_mean_and_has_data()
    {
        var averager = new Averager();
        averager.Add(10);
        averager.Add(20);

        averager.Reset();

        Assert.False(averager.HasData);
        Assert.Equal(0.0, averager.Mean, 3);
    }

    [Fact]
    public void Count_reflects_number_of_samples_added()
    {
        var averager = new Averager();
        averager.Add(1);
        averager.Add(2);
        averager.Add(3);

        Assert.Equal(3, averager.Count);
    }

    [Fact]
    public void MaxSamples_null_behaves_as_unbounded_cumulative_average()
    {
        var averager = new Averager(maxSamples: null);
        foreach (int sample in new[] { 1, 2, 3, 4, 5 })
            averager.Add(sample);

        Assert.Equal(5, averager.Count);
        Assert.Equal(3.0, averager.Mean, 3);
    }

    [Fact]
    public void MaxSamples_bounds_count_to_the_window_size()
    {
        var averager = new Averager(maxSamples: 3);
        foreach (int sample in new[] { 1, 2, 3, 4 })
            averager.Add(sample);

        Assert.Equal(3, averager.Count);
    }

    [Fact]
    public void MaxSamples_mean_reflects_only_the_most_recent_window()
    {
        var averager = new Averager(maxSamples: 3);
        foreach (int sample in new[] { 1, 2, 3, 4 })
            averager.Add(sample);

        // Oldest sample (1) has been evicted; window is now {2, 3, 4}.
        Assert.Equal(3.0, averager.Mean, 3);
    }

    [Fact]
    public void MaxSamples_reset_clears_window_and_allows_fresh_tracking()
    {
        var averager = new Averager(maxSamples: 2);
        averager.Add(100);
        averager.Add(200);
        averager.Add(300);

        averager.Reset();

        Assert.False(averager.HasData);
        Assert.Equal(0.0, averager.Mean, 3);

        averager.Add(10);
        averager.Add(20);
        averager.Add(30);

        Assert.Equal(2, averager.Count);
        Assert.Equal(25.0, averager.Mean, 3);
    }

    [Fact]
    public void MaxSamples_zero_or_negative_throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Averager(maxSamples: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Averager(maxSamples: -1));
    }
}
