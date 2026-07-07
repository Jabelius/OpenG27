using HidSharp;

namespace OpenG27.Core;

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

        SwitchCompatToNativeAndStart(compat);
    }

    /// <summary>
    /// Connects to a SPECIFIC HID device chosen by the user (by its
    /// <see cref="HidDevice.DevicePath"/>), for the case where the PID-filtered
    /// auto-detect in <see cref="Connect()"/> can't find the wheel. If the
    /// chosen device is a G27 still in compat mode (PID <see cref="PidCompat"/>)
    /// it takes the same native-switch + re-enumeration path as the auto
    /// connect; any other device (native C29B, or an unexpected PID the user is
    /// force-connecting to) is opened directly so at least input flows and FFB
    /// works if the device speaks lg4ff. Blocking — call from a background
    /// thread, not the UI thread.
    /// </summary>
    public void Connect(string devicePath)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
            throw new ArgumentException("A device path is required.", nameof(devicePath));

        Disconnect();

        var device = DeviceList.Local.GetHidDevices()
            .FirstOrDefault(d => string.Equals(SafePath(d), devicePath, StringComparison.OrdinalIgnoreCase));
        if (device is null)
            throw new InvalidOperationException("The selected device is no longer present. Click Refresh and pick it again.");

        // A compat-mode G27 needs the native switch + re-enumeration before it
        // can be opened as the input/FFB device; everything else opens directly.
        if (device.ProductID == PidCompat)
            SwitchCompatToNativeAndStart(device);
        else
            OpenAndStart(device, $"Connected: {SafeName(device)} (maxIn={InputReportLength})");
    }

    /// <summary>Connects to the specific device described by <paramref name="info"/> (see <see cref="Connect(string)"/>).</summary>
    public void Connect(HidDeviceInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        Connect(info.DevicePath);
    }

    /// <summary>
    /// Sends the native-mode switch to a compat-mode (0xC294) device, waits for
    /// the USB re-enumeration, then opens the resulting native (0xC29B) node and
    /// starts the read loop. Shared by the auto <see cref="Connect()"/> and the
    /// manual <see cref="Connect(string)"/> paths.
    /// </summary>
    private void SwitchCompatToNativeAndStart(HidDevice compat)
    {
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

        OpenAndStart(reopened, $"Connected: {SafeName(reopened)} (maxIn={InputReportLength})");
    }

    /// <summary>
    /// Enumerates EVERY currently-visible HID device as a lightweight, read-only
    /// info record — deliberately unfiltered (no VID/PID filter), because the
    /// point is to let the user SEE and pick a wheel that the PID-filtered
    /// auto-detect in <see cref="Connect()"/> misses. Never throws: any device
    /// whose details can't be read is skipped, and its name falls back to a
    /// placeholder rather than aborting the whole enumeration.
    /// </summary>
    public static IReadOnlyList<HidDeviceInfo> ListDevices()
    {
        var list = new List<HidDeviceInfo>();
        foreach (var d in DeviceList.Local.GetHidDevices())
        {
            try
            {
                list.Add(new HidDeviceInfo(SafeName(d), d.VendorID, d.ProductID, d.DevicePath));
            }
            catch
            {
                // Skip any device we can't read at all — never let one bad
                // device abort the enumeration the user is relying on.
            }
        }
        return list;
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

    private static string SafeName(HidDevice d)
    {
        try { return d.GetFriendlyName(); }
        catch { return "Unknown HID device"; }
    }

    private static string SafePath(HidDevice d)
    {
        try { return d.DevicePath; }
        catch { return string.Empty; }
    }
}

/// <summary>
/// Lightweight, read-only snapshot of a HID device for the manual device
/// picker (see <see cref="G27Device.ListDevices"/>). <see cref="Vid"/>/<see cref="Pid"/>
/// are the raw USB vendor/product IDs; <see cref="DevicePath"/> is the stable
/// handle used to reconnect via <see cref="G27Device.Connect(string)"/>.
/// </summary>
public sealed record HidDeviceInfo(string Name, int Vid, int Pid, string DevicePath)
{
    /// <summary>True when this looks like a Logitech G27 (native 0xC29B or compat 0xC294).</summary>
    public bool IsG27 => Vid == G27Device.Vid && (Pid == G27Device.Pid || Pid == G27Device.PidCompat);

    /// <summary>True for any Logitech device (VID 0x046D), used to sort the wheel to the top of the picker.</summary>
    public bool IsLogitech => Vid == G27Device.Vid;

    /// <summary>Combo-box label, e.g. <c>"G27 Racing Wheel  —  VID_046D/PID_C294"</c>.</summary>
    public string ToDisplayString() => $"{Name}  —  VID_{Vid:X4}/PID_{Pid:X4}";
}
