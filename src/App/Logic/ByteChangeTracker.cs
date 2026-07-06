namespace OpenG27FFB.App.Logic;

/// <summary>
/// Pure helper that compares two consecutive raw HID reports and returns the
/// byte indices whose value changed. Used to drive the "flash the byte that
/// just changed" highlighting in the live raw-report view.
/// </summary>
public static class ByteChangeTracker
{
    /// <summary>
    /// Returns the indices where <paramref name="current"/> differs from
    /// <paramref name="previous"/>. If <paramref name="previous"/> is null
    /// (no baseline yet, e.g. the very first report), no indices are
    /// reported as changed. If the arrays differ in length, only the
    /// overlapping range is compared.
    /// </summary>
    public static IReadOnlyList<int> GetChangedIndices(byte[]? previous, byte[] current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (previous is null)
            return Array.Empty<int>();

        var changed = new List<int>();
        int len = Math.Min(previous.Length, current.Length);
        for (int i = 0; i < len; i++)
        {
            if (previous[i] != current[i])
                changed.Add(i);
        }
        return changed;
    }
}
