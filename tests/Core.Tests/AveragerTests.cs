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
}
