using System.Runtime.InteropServices;

namespace OpenG27FFB.VJoy;

/// <summary>
/// Direct P/Invoke bindings for vJoy's native x64 <c>vJoyInterface.dll</c>
/// (vendored at <c>libs\vjoy\x64\vJoyInterface.dll</c>, copied next to the
/// app output — see VJoy.csproj). We bind the native C DLL rather than the
/// shipped <c>vJoyInterfaceWrap.dll</c> because that wrapper is a C++/CLI
/// mixed-mode assembly built against an old CLR and cannot be loaded by a
/// net9.0 process. Only the input-side entry points needed to acquire
/// device 1 and feed axes/buttons are declared here — FFB receive
/// (FfbRegisterGenCB and friends) is a separate, later task.
/// </summary>
internal static class NativeVJoy
{
    private const string Dll = "vJoyInterface.dll";

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool vJoyEnabled();

    /// <summary>Device status: 0=OWNED, 1=FREE, 2=BUSY, 3=MISSING, 4=UNKNOWN.</summary>
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int GetVJDStatus(uint rID);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool AcquireVJD(uint rID);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void RelinquishVJD(uint rID);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool ResetVJD(uint rID);

    /// <summary>Sets an axis. Value must be in [1, 32768]; Axis is a HID usage (see <see cref="VJoyAxis"/>).</summary>
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SetAxis(int Value, uint rID, uint Axis);

    /// <summary>Sets a button state. nBtn is 1-based.</summary>
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SetBtn(bool Value, uint rID, byte nBtn);
}

/// <summary>Device status values returned by <see cref="NativeVJoy.GetVJDStatus"/>.</summary>
internal enum VJoyDeviceStatus
{
    Owned = 0,
    Free = 1,
    Busy = 2,
    Missing = 3,
    Unknown = 4
}

/// <summary>HID usages for the axes vJoy device 1 is configured with (see <c>VJoySetup.VJoyConfigArgs</c>: X Y Z Rx).</summary>
internal static class VJoyAxis
{
    internal const uint X = 0x30;
    internal const uint Y = 0x31;
    internal const uint Z = 0x32;
    internal const uint Rx = 0x33;
}
