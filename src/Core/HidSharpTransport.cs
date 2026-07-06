using HidSharp;

namespace OpenG27FFB.Core;

/// <summary>
/// <see cref="IWheelTransport"/> implementation backed by a live HidSharp
/// <see cref="HidStream"/>. Prepends the report-id byte (0x00) to the 7
/// lg4ff command bytes before writing.
/// </summary>
public sealed class HidSharpTransport : IWheelTransport
{
    private readonly HidStream _stream;
    private readonly object _writeLock = new();

    public HidSharpTransport(HidStream stream, int maxOutputReportLength)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        // Output buffer must include the leading report-id byte; the G27's
        // reported max output length (8) already accounts for it, but guard
        // against a device that (mis)reports something smaller.
        MaxReport = Math.Max(maxOutputReportLength, 8);
    }

    public int MaxReport { get; }

    public void Write(byte[] report7)
    {
        ArgumentNullException.ThrowIfNull(report7);
        var buf = new byte[MaxReport];
        buf[0] = 0x00; // report id
        Array.Copy(report7, 0, buf, 1, Math.Min(report7.Length, buf.Length - 1));

        // HidSharp streams are not documented as thread-safe for concurrent
        // writers; the read loop only reads, but FFB commands can be issued
        // from timer/UI callbacks, so serialize writes defensively.
        lock (_writeLock)
        {
            _stream.Write(buf);
        }
    }
}
