namespace OpenG27FFB.Core;

/// <summary>
/// Abstraction over the raw HID output channel to the wheel. Implementations
/// are responsible for prepending the report-id byte (0x00) to the 7 command
/// bytes before writing to the device.
/// </summary>
public interface IWheelTransport
{
    int MaxReport { get; }

    void Write(byte[] report7);
}
