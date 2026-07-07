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
    /// Connects to the G27 and starts the continuous background input-read
    /// loop. If the wheel is ALREADY in native mode (0xC29B) — which persists
    /// until the wheel is power-cycled — it is opened directly with NO
    /// native-mode switch and NO USB re-enumeration. This matters a lot when a
    /// game is using the wheel at the same time: the re-enumeration makes the
    /// game re-detect the device and reshuffle its axis bindings (forcing the
    /// user to rebind pedals every reconnect), so we avoid it whenever we can.
    /// Only a wheel found solely in "Driving Force GT" compatibility mode
    /// (0xC294) gets the switch (which triggers the ~3s re-enumeration).
    /// Blocking — call from a background thread, not the UI thread.
    /// </summary>
    public void Connect()
    {
        Disconnect();

        // Fast path: wheel already in native mode → open directly, no switch,
        // no re-enumeration, no disruption to a game currently using it.
        var native = DeviceList.Local.GetHidDevices(Vid, Pid)
            .OrderByDescending(d => SafeLen(() => d.GetMaxOutputReportLength()))
            .FirstOrDefault();
        if (native is not null)
        {
            OpenAndStart(native, "Connected (already native)");
            return;
        }

        // Otherwise the wheel is only in compat (C294) mode: send the native
        // switch, wait for the USB re-enumeration, then open the new C29B node.
        var compat = DeviceList.Local.GetHidDevices(Vid, PidCompat)
            .OrderByDescending(d => SafeLen(() => d.GetMaxOutputReportLength()))
            .FirstOrDefault();
        if (compat is null)
            throw new InvalidOperationException("G27 not found (VID_046D/PID_C29B or compat C294). Check it is plugged in.");

        if (!compat.TryOpen(SharedOpenConfiguration, out HidStream tempStream))
            throw new InvalidOperationException("Could not open G27 (device may be held exclusively by another process/driver).");

        using (tempStream)
        {
            var initTransport = new HidSharpTransport(tempStream, compat.GetMaxOutputReportLength());
            initTransport.Write(Lg4ffReports.NativeSwitch());
        }

        StatusChanged?.Invoke(this, "Sent native-mode switch; waiting for USB re-enumeration...");
        Thread.Sleep(3000);

        var reopened = DeviceList.Local.GetHidDevices(Vid, Pid)
            .OrderByDescending(d => SafeLen(() => d.GetMaxOutputReportLength()))
            .FirstOrDefault();
        if (reopened is null)
            throw new InvalidOperationException("G27 did not re-enumerate after native-mode switch.");

        OpenAndStart(reopened, $"Connected: {reopened.GetFriendlyName()} (maxIn={InputReportLength})");
    }

    /// <summary>Opens the given (native-mode) device, wires up the transport, and starts the read loop.</summary>
    private void OpenAndStart(HidDevice device, string statusMessage)
    {
        if (!device.TryOpen(SharedOpenConfiguration, out HidStream stream))
            throw new InvalidOperationException("Could not open the native-mode G27 (device may be held exclusively by another process/driver).");

        _stream = stream;
        InputReportLength = Math.Max(1, device.GetMaxInputReportLength());
        _stream.ReadTimeout = 300;
        Transport = new HidSharpTransport(stream, device.GetMaxOutputReportLength());
        IsConnected = true;

        _running = true;
        _readThread = new Thread(ReadLoop) { IsBackground = true, Name = "G27-ReadLoop" };
        _readThread.Start();

        StatusChanged?.Invoke(this, statusMessage);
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
