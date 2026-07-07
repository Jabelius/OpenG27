using HidSharp;

namespace OpenG27FFB.Core;

/// <summary>
/// Owns the lifecycle of a G27 HID connection: enumerate, switch to native
/// mode (which triggers a USB re-enumeration), reopen, and then run a
/// continuous background read loop that raises <see cref="InputReportReceived"/>
/// for every input report. Also exposes an <see cref="IWheelTransport"/> for
/// sending FFB test commands over the same device handle.
///
/// This class is UI-framework agnostic: <see cref="InputReportReceived"/>,
/// <see cref="StatusChanged"/> and <see cref="ReadError"/> are raised on the
/// background read thread (or, for the initial connect handshake, on
/// whatever thread called <see cref="Connect"/>). Callers that need to touch
/// UI elements must marshal to their UI thread themselves (e.g. via
/// Dispatcher).
/// </summary>
public sealed class G27Device : IDisposable
{
    public const int Vid = 0x046D;
    public const int Pid = 0xC29B;

    /// <summary>
    /// PID the G27 enumerates as in its default "Driving Force GT"
    /// compatibility mode (before the native-mode switch promotes it to
    /// <see cref="Pid"/> = 0xC29B). The wheel powers on in this mode, so
    /// Connect must find it here too and send the native switch.
    /// </summary>
    public const int PidCompat = 0xC294;

    private HidStream? _stream;
    private Thread? _readThread;
    private volatile bool _running;

    /// <summary>
    /// This app is a control panel meant to run concurrently with a game that
    /// is also reading the same G27 (the app writes lg4ff output/config
    /// commands; the game reads input) — so the wheel must be opened
    /// non-exclusively. HidSharp's own <c>OpenOption.Exclusive</c> layer
    /// already defaults to false, but it is set explicitly here so shared
    /// access is a deliberate, documented design choice rather than an
    /// incidental default that could silently change.
    /// </summary>
    private static readonly OpenConfiguration SharedOpenConfiguration = CreateSharedOpenConfiguration();

    private static OpenConfiguration CreateSharedOpenConfiguration()
    {
        var config = new OpenConfiguration();
        config.SetOption(OpenOption.Exclusive, false);
        return config;
    }

    public event EventHandler<byte[]>? InputReportReceived;
    public event EventHandler<string>? StatusChanged;
    public event EventHandler<Exception>? ReadError;

    public bool IsConnected { get; private set; }
    public IWheelTransport? Transport { get; private set; }
    public int InputReportLength { get; private set; }

    /// <summary>
    /// Enumerates the G27, sends the native-mode switch, waits for the
    /// device to USB-reset and re-enumerate, reopens it, and starts the
    /// continuous background input-read loop. Blocking (includes a ~3s
    /// sleep for re-enumeration) — call from a background thread, not the
    /// UI thread.
    /// </summary>
    public void Connect()
    {
        Disconnect();

        // Find the wheel whether it is in native mode (0xC29B) or in the
        // default "Driving Force GT" compatibility mode (0xC294) — sending the
        // native switch below promotes a C294 device to C29B (and is harmless
        // if it is already C29B).
        var initial = DeviceList.Local.GetHidDevices(Vid, Pid)
            .Concat(DeviceList.Local.GetHidDevices(Vid, PidCompat))
            .OrderByDescending(d => SafeLen(() => d.GetMaxOutputReportLength()))
            .FirstOrDefault();
        if (initial is null)
            throw new InvalidOperationException("G27 not found (VID_046D/PID_C29B or compat C294). Check it is plugged in.");

        if (!initial.TryOpen(SharedOpenConfiguration, out HidStream tempStream))
            throw new InvalidOperationException("Could not open G27 (device may be held exclusively by another process/driver).");

        using (tempStream)
        {
            var initTransport = new HidSharpTransport(tempStream, initial.GetMaxOutputReportLength());
            initTransport.Write(Lg4ffReports.NativeSwitch());
        }

        StatusChanged?.Invoke(this, "Sent native-mode switch; waiting for USB re-enumeration...");
        Thread.Sleep(3000);

        var reopened = DeviceList.Local.GetHidDevices(Vid, Pid)
            .OrderByDescending(d => SafeLen(() => d.GetMaxOutputReportLength()))
            .FirstOrDefault();
        if (reopened is null)
            throw new InvalidOperationException("G27 did not re-enumerate after native-mode switch.");

        if (!reopened.TryOpen(SharedOpenConfiguration, out HidStream stream))
            throw new InvalidOperationException("Reopen failed after native-mode switch.");

        _stream = stream;
        InputReportLength = Math.Max(1, reopened.GetMaxInputReportLength());
        _stream.ReadTimeout = 300;
        Transport = new HidSharpTransport(stream, reopened.GetMaxOutputReportLength());
        IsConnected = true;

        _running = true;
        _readThread = new Thread(ReadLoop) { IsBackground = true, Name = "G27-ReadLoop" };
        _readThread.Start();

        StatusChanged?.Invoke(this, $"Connected: {reopened.GetFriendlyName()} (maxIn={InputReportLength})");
    }

    /// <summary>
    /// Blocking read loop, intended to run on its own background thread for
    /// the lifetime of the connection. Deliberately simple: a blocking Read
    /// with a modest timeout, looping and raising an event on every
    /// successful read. Timeouts are expected (no new report yet) and are
    /// swallowed; any other exception ends the loop and is reported via
    /// <see cref="ReadError"/>.
    /// </summary>
    private void ReadLoop()
    {
        var buf = new byte[InputReportLength];
        while (_running)
        {
            try
            {
                int n = _stream!.Read(buf, 0, buf.Length);
                if (n > 0)
                {
                    var copy = new byte[InputReportLength];
                    Array.Copy(buf, copy, Math.Min(n, InputReportLength));
                    InputReportReceived?.Invoke(this, copy);
                }
            }
            catch (TimeoutException)
            {
                // No report within the timeout window — expected, keep looping.
            }
            catch (Exception ex)
            {
                if (_running)
                    ReadError?.Invoke(this, ex);
                break;
            }
        }
    }

    public void Disconnect()
    {
        _running = false;
        try { _readThread?.Join(500); } catch { /* best effort */ }
        _readThread = null;

        try { _stream?.Dispose(); } catch { /* best effort */ }
        _stream = null;

        Transport = null;
        IsConnected = false;
    }

    public void Dispose() => Disconnect();

    private static int SafeLen(Func<int> f)
    {
        try { return f(); }
        catch { return -1; }
    }
}
