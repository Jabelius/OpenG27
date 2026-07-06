using OpenG27FFB.App.Logic;
using Xunit;

namespace App.Tests;

public class ByteChangeTrackerTests
{
    [Fact]
    public void No_baseline_reports_no_changes()
    {
        var current = new byte[] { 1, 2, 3 };
        var changed = ByteChangeTracker.GetChangedIndices(null, current);
        Assert.Empty(changed);
    }

    [Fact]
    public void Identical_reports_have_no_changes()
    {
        var previous = new byte[] { 0x01, 0x02, 0x03 };
        var current = new byte[] { 0x01, 0x02, 0x03 };
        var changed = ByteChangeTracker.GetChangedIndices(previous, current);
        Assert.Empty(changed);
    }

    [Fact]
    public void Single_byte_change_is_detected_at_correct_index()
    {
        var previous = new byte[] { 0x00, 0x80, 0xFF, 0x10 };
        var current = new byte[] { 0x00, 0x81, 0xFF, 0x10 };
        var changed = ByteChangeTracker.GetChangedIndices(previous, current);
        Assert.Equal(new[] { 1 }, changed);
    }

    [Fact]
    public void Multiple_byte_changes_are_all_detected()
    {
        var previous = new byte[] { 0x00, 0x00, 0x00, 0x00 };
        var current = new byte[] { 0x01, 0x00, 0x02, 0x00 };
        var changed = ByteChangeTracker.GetChangedIndices(previous, current);
        Assert.Equal(new[] { 0, 2 }, changed);
    }

    [Fact]
    public void Only_overlapping_range_is_compared_when_lengths_differ()
    {
        var previous = new byte[] { 0x01, 0x02 };
        var current = new byte[] { 0x01, 0x99, 0xFF };
        var changed = ByteChangeTracker.GetChangedIndices(previous, current);
        Assert.Equal(new[] { 1 }, changed);
    }

    [Fact]
    public void Null_current_throws()
    {
        Assert.Throws<ArgumentNullException>(() => ByteChangeTracker.GetChangedIndices(new byte[] { 1 }, null!));
    }
}
