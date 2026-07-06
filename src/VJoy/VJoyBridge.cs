using OpenG27FFB.Core;

namespace OpenG27FFB.VJoy;

/// <summary>Outcome of a <see cref="VJoyBridge.Start"/> call.</summary>
public sealed record BridgeStartResult(bool Success, string Message);

/// <summary>
/// Input-only bridge that mirrors the real G27's calibrated steering/pedal
/// axes (and a best-effort button bitmask) into vJoy device 1, so DirectInput
/// games (Wreckfest) can read a clean virtual wheel instead of the G27's
/// native-mode HID descriptor directly.
///
/// This is deliberately one-directional: it only ever calls <c>SetAxis</c>/
/// <c>SetBtn</c> on vJoy. It never registers an FFB receive callback — that
/// is a separate, later task (see repo notes on FfbRegisterGenCB).
///
/// All native vJoy calls are wrapped so a missing/broken vJoy install (no
/// vJoyInterface.dll, wrong bitness, driver not running) degrades to a
/// reported unavailable/failed status rather than crashing the app.
/// </summary>
public sealed class VJoyBridge : IDisposable
{
    private const uint DeviceId = 1;

    /// <summary>Number of vJoy buttons to feed from <see cref="G27RawState.Buttons"/>, matching the 16 buttons vJoyConfig sets up for device 1 (see VJoySetup.VJoyConfigArgs).</summary>
    private const int ButtonCount = 16;

    /// <summary>
    /// Whether to forward G27 button/gear bits to vJoy. Disabled until the
    /// exact bit positions are mapped — the current raw bitmask (report bytes
    /// idx9..11) has non-zero rest baselines and produces stuck-button noise.
    /// </summary>
    private static readonly bool ForwardButtons = false;

    /// <summary>True once <see cref="Start"/> has successfully acquired device 1 and <see cref="Stop"/> has not been called since.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>
    /// True if vJoy's driver is enabled and device 1 is either free or
    /// already owned by this process — i.e. usable by <see cref="Start"/>.
    /// </summary>
    public bool VJoyAvailable()
    {
        try
        {
            if (!NativeVJoy.vJoyEnabled())
                return false;

            int status = NativeVJoy.GetVJDStatus(DeviceId);
            return status == (int)VJoyDeviceStatus.Free || status == (int)VJoyDeviceStatus.Owned;
        }
        catch (Exception ex) when (IsNativeLoadFailure(ex))
        {
            return false;
        }
    }

    /// <summary>Short human-readable status line for the UI, e.g. "vJoy: available (device 1 free)".</summary>
    public string DescribeAvailability()
    {
        try
        {
            if (!NativeVJoy.vJoyEnabled())
                return "vJoy: not available (driver not enabled)";

            var status = (VJoyDeviceStatus)NativeVJoy.GetVJDStatus(DeviceId);
            return status switch
            {
                VJoyDeviceStatus.Free => "vJoy: available (device 1 free)",
                VJoyDeviceStatus.Owned => IsRunning
                    ? "vJoy: device 1 owned (bridge running)"
                    : "vJoy: available (device 1 already owned)",
                VJoyDeviceStatus.Busy => "vJoy: device 1 busy (owned by another application)",
                VJoyDeviceStatus.Missing => "vJoy: device 1 missing — run \"Set up vJoy\" to configure it",
                _ => "vJoy: device 1 status unknown"
            };
        }
        catch (Exception ex) when (IsNativeLoadFailure(ex))
        {
            return "vJoy: not available (vJoyInterface.dll not found — install vJoy first)";
        }
    }

    /// <summary>Acquires and resets vJoy device 1. Safe to call repeatedly; a no-op if already running.</summary>
    public BridgeStartResult Start()
    {
        if (IsRunning)
            return new BridgeStartResult(true, "Bridge already running (device 1 owned).");

        try
        {
            if (!NativeVJoy.vJoyEnabled())
                return new BridgeStartResult(false, "vJoy driver is not enabled.");

            var status = (VJoyDeviceStatus)NativeVJoy.GetVJDStatus(DeviceId);
            if (status != VJoyDeviceStatus.Free && status != VJoyDeviceStatus.Owned)
                return new BridgeStartResult(false, $"vJoy device 1 is not acquirable (status: {status}).");

            if (!NativeVJoy.AcquireVJD(DeviceId))
                return new BridgeStartResult(false, "AcquireVJD(1) failed.");

            NativeVJoy.ResetVJD(DeviceId);
            IsRunning = true;
            return new BridgeStartResult(true, "vJoy device 1 owned — bridge running.");
        }
        catch (Exception ex) when (IsNativeLoadFailure(ex))
        {
            return new BridgeStartResult(false, $"vJoy native library unavailable: {ex.Message}");
        }
    }

    /// <summary>Relinquishes vJoy device 1. Safe to call when not running (no-op).</summary>
    public void Stop()
    {
        if (!IsRunning)
            return;

        try
        {
            NativeVJoy.RelinquishVJD(DeviceId);
        }
        catch (Exception ex) when (IsNativeLoadFailure(ex))
        {
            // Best-effort — nothing more we can do if the native library
            // has already gone away.
        }
        finally
        {
            IsRunning = false;
        }
    }

    /// <summary>
    /// Normalizes <paramref name="raw"/> via <paramref name="cfg"/>'s
    /// calibration, maps to vJoy's axis range, and pushes X (steering),
    /// Y (throttle), Z (brake), Rx (clutch), and up to <see cref="ButtonCount"/>
    /// buttons to vJoy device 1. No-op if <see cref="Start"/> has not
    /// (successfully) been called.
    /// </summary>
    public void Update(G27RawState raw, DeviceConfig cfg)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        if (!IsRunning)
            return;

        double steer = cfg.Steering.Normalize(raw.Steering, cfg.Deadzone);
        double throttle = cfg.Throttle.Normalize(raw.Throttle);  // idx8 (hardware-confirmed)
        double brake = cfg.Brake.Normalize(raw.Brake);           // idx7
        double clutch = cfg.Clutch.Normalize(raw.Clutch);        // idx6

        try
        {
            NativeVJoy.SetAxis(VJoyAxisMapping.MapSteering(steer), DeviceId, VJoyAxis.X);
            NativeVJoy.SetAxis(VJoyAxisMapping.MapPedal(throttle), DeviceId, VJoyAxis.Y);
            NativeVJoy.SetAxis(VJoyAxisMapping.MapPedal(brake), DeviceId, VJoyAxis.Z);
            NativeVJoy.SetAxis(VJoyAxisMapping.MapPedal(clutch), DeviceId, VJoyAxis.Rx);

            // Button forwarding is intentionally DISABLED: the raw G27 report
            // bytes idx9..11 (source of raw.Buttons) carry non-zero baselines
            // at rest (e.g. 0x67/0x77/0x98), so forwarding them bit-for-bit
            // lit up ~half of vJoy's buttons even when nothing was pressed —
            // making the virtual wheel look faulty (stuck buttons), which can
            // cause games to reject it. Axes (steering/pedals) are what matter
            // for driving. Re-enable once the exact button/gear bit positions
            // are reverse-engineered via the Monitor's bit grid.
            if (ForwardButtons)
            {
                for (int i = 0; i < ButtonCount; i++)
                {
                    bool pressed = ((raw.Buttons >> i) & 1UL) != 0;
                    NativeVJoy.SetBtn(pressed, DeviceId, (byte)(i + 1));
                }
            }
        }
        catch (Exception ex) when (IsNativeLoadFailure(ex))
        {
            // vJoy disappeared mid-session (driver stopped, device revoked,
            // etc.) — stop trying until the user restarts the bridge.
            IsRunning = false;
        }
    }

    public void Dispose() => Stop();

    private static bool IsNativeLoadFailure(Exception ex) =>
        ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException;
}
