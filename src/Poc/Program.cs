using HidSharp;

// Phase 0 PoC / Validation Gate — consolidated Tasks 1-3.
// Enumerates the G27, switches it to native mode (USB re-enumeration),
// sets 900 deg rotation range, then runs the force gate
// (constant force left/right, stop, autocenter on/off).
//
// NOTE: this program physically moves the wheel. Run manually via
// `dotnet run --project src/Poc` — do not invoke from automation.

const int VID = 0x046D;
const int PID = 0xC29B;

// --- Task 1: enumerate ---
var initial = DeviceList.Local.GetHidDevices(VID, PID).ToList();
if (initial.Count == 0)
{
    Console.WriteLine("G27 not found (VID_046D/PID_C29B). Check the wheel is plugged in and powered.");
    return;
}

foreach (var d in initial)
    Console.WriteLine($"Found: {d.GetFriendlyName()} | maxOut={Safe(() => d.GetMaxOutputReportLength())} path={d.DevicePath}");

// --- Task 2: open, switch to native mode, wait for re-enumeration ---
var dev = initial
    .OrderByDescending(d => Safe(() => d.GetMaxOutputReportLength()))
    .FirstOrDefault();

if (dev is null)
{
    Console.WriteLine("No usable G27 HID device found.");
    return;
}

if (!dev.TryOpen(out HidStream stream))
{
    Console.WriteLine("Could not open G27 for output (likely held exclusively — do Phase 1 env prep).");
    return;
}

using (stream)
{
    int len = dev.GetMaxOutputReportLength(); // includes report-id byte
    void Cmd(params byte[] c7)
    {
        var buf = new byte[len]; // buf[0] = report id 0x00
        Array.Copy(c7, 0, buf, 1, Math.Min(c7.Length, len - 1));
        stream.Write(buf);
    }

    Console.WriteLine("Switching to native G27 mode...");
    Cmd(0xF8, 0x09, 0x04, 0x01, 0x00, 0x00, 0x00); // native switch (device USB-resets)
    Thread.Sleep(3000); // wait for re-enumeration
}

// Reopen after reset.
var dev2 = DeviceList.Local.GetHidDevices(VID, PID)
    .OrderByDescending(d => Safe(() => d.GetMaxOutputReportLength()))
    .FirstOrDefault();

if (dev2 is null)
{
    Console.WriteLine("G27 did not re-enumerate after native-mode switch.");
    return;
}

if (!dev2.TryOpen(out HidStream s2))
{
    Console.WriteLine("Reopen failed.");
    return;
}

using (s2)
{
    int len = dev2.GetMaxOutputReportLength();
    void Cmd(params byte[] c7)
    {
        var b = new byte[len];
        Array.Copy(c7, 0, b, 1, Math.Min(c7.Length, len - 1));
        s2.Write(b);
    }

    // --- Task 2 (cont.): set rotation range to 900 deg ---
    Console.WriteLine("Setting range to 900 deg...");
    Cmd(0xF8, 0x81, 0x84, 0x03, 0x00, 0x00, 0x00); // 900 = 0x0384
    Console.WriteLine("Range set. Rotate the wheel — it should hit soft stops at ~900 deg.");

    // --- Task 3: force gate ---
    Console.WriteLine("Constant force LEFT (2s)...");
    Cmd(0x11, 0x08, 0x40, 0x80, 0x00, 0x00, 0x00); // force < 0x80 => one direction
    Thread.Sleep(2000);

    Console.WriteLine("Constant force RIGHT (2s)...");
    Cmd(0x11, 0x08, 0xC0, 0x80, 0x00, 0x00, 0x00); // force > 0x80 => other direction
    Thread.Sleep(2000);

    Console.WriteLine("Stop force.");
    Cmd(0xF3, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00); // stop effects

    Console.WriteLine("Autocenter spring ON (turn wheel, feel it pull to center)...");
    Cmd(0xFE, 0x0D, 0x07, 0x07, 0x80, 0x00, 0x00); // set spring
    Cmd(0x14, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00); // enable autocenter
    Thread.Sleep(4000);
    Cmd(0xF5, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00); // disable autocenter

    Console.WriteLine("GATE RESULT: if the wheel pushed left, right, and self-centered => user-mode FFB WORKS.");
}

static int Safe(Func<int> f)
{
    try { return f(); }
    catch { return -1; }
}
