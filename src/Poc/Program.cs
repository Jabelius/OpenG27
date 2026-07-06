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

// --- Dev tool: range test — set a tight range vs full range so the user can
//     feel whether the lg4ff SetRange soft-lock actually works on this wheel. ---
if (args.Length > 0 && args[0] == "range")
{
    var rd = DeviceList.Local.GetHidDevices(VID, PID)
        .OrderByDescending(d => Safe(() => d.GetMaxOutputReportLength())).FirstOrDefault();
    if (rd is null || !rd.TryOpen(out HidStream rs))
    { Console.WriteLine("Could not open G27 for output (close Wreckfest and our app first)."); return; }
    using (rs)
    {
        int len = rd.GetMaxOutputReportLength();
        void Cmd(params byte[] c7){ var b=new byte[len]; Array.Copy(c7,0,b,1,Math.Min(c7.Length,len-1)); rs.Write(b); }

        Console.WriteLine("Native mode switch...");
        Cmd(0xF8, 0x09, 0x04, 0x01, 0x00, 0x00, 0x00);
        Thread.Sleep(3000);
    }
    // reopen after reset
    var rd2 = DeviceList.Local.GetHidDevices(VID, PID)
        .OrderByDescending(d => Safe(() => d.GetMaxOutputReportLength())).FirstOrDefault();
    if (rd2 is null || !rd2.TryOpen(out HidStream rs2)) { Console.WriteLine("Reopen failed."); return; }
    using (rs2)
    {
        int len = rd2.GetMaxOutputReportLength();
        void Cmd(params byte[] c7){ var b=new byte[len]; Array.Copy(c7,0,b,1,Math.Min(c7.Length,len-1)); rs2.Write(b); }

        Console.WriteLine("Setting range to 200 deg — turn the wheel, it should hit a soft stop MUCH sooner (about a quarter turn each way). ~8s...");
        Cmd(0xF8, 0x81, 200 & 0xFF, (200 >> 8) & 0xFF, 0, 0, 0);  // 200 -> 0xC8,0x00
        Thread.Sleep(8000);

        Console.WriteLine("Setting range to 900 deg — now it should turn much further (nearly 2.5 turns lock-to-lock). ~8s...");
        Cmd(0xF8, 0x81, 900 & 0xFF, (900 >> 8) & 0xFF, 0, 0, 0);  // 900 -> 0x84,0x03
        Thread.Sleep(8000);

        Console.WriteLine("RANGE TEST DONE: did the soft-stop distance clearly change between 200 and 900?");
    }
    return;
}

// --- Dev tool: list all G27 HID collections (path, input length, usage) ---
if (args.Length > 0 && args[0] == "list")
{
    foreach (var d in DeviceList.Local.GetHidDevices(VID, PID))
    {
        int mi = Safe(() => d.GetMaxInputReportLength());
        int mo = Safe(() => d.GetMaxOutputReportLength());
        string usages = "?";
        try
        {
            var rd = d.GetReportDescriptor();
            var us = new List<string>();
            foreach (var item in rd.DeviceItems)
                foreach (var u in item.Usages.GetAllValues())
                    us.Add("0x" + u.ToString("X4"));
            usages = string.Join(",", us);
        }
        catch (Exception ex) { usages = "err:" + ex.Message; }
        Console.WriteLine($"maxIn={mi,3} maxOut={mo,3} usages=[{usages}]");
        Console.WriteLine($"    path={d.DevicePath}");
    }
    return;
}

// --- Dev tool: input-report capture (Task 7 fixtures) ---
// `dotnet run --project src/Poc dump` : switches wheel to native mode, then
// prints each CHANGED input report (elapsed ms + hex) for ~45s while you move
// controls. Used to derive the G27 input byte layout.
if (args.Length > 0 && args[0] == "dump")
{
    // Ensure native G27 mode first (input layout differs in compat/DFGT mode).
    var od = DeviceList.Local.GetHidDevices(VID, PID)
        .OrderByDescending(d => Safe(() => d.GetMaxOutputReportLength())).FirstOrDefault();
    if (od is not null && od.TryOpen(out HidStream os))
    {
        int ol = od.GetMaxOutputReportLength();
        var b = new byte[ol];
        byte[] sw2 = { 0xF8, 0x09, 0x04, 0x01, 0x00, 0x00, 0x00 };
        Array.Copy(sw2, 0, b, 1, Math.Min(sw2.Length, ol - 1));
        os.Write(b);
        os.Dispose();
        Console.WriteLine("Sent native-mode switch; waiting for re-enumeration...");
        Thread.Sleep(3000);
    }

    HidStream? istream = null; HidDevice? idev = null; int ilen = 0;
    foreach (var d in DeviceList.Local.GetHidDevices(VID, PID)
                 .OrderByDescending(d => Safe(() => d.GetMaxInputReportLength())))
    {
        if (d.TryOpen(out var st)) { idev = d; istream = st; ilen = Math.Max(1, d.GetMaxInputReportLength()); break; }
    }
    if (istream is null) { Console.WriteLine("Could not open G27 input interface."); return; }

    string capPath = args.Length > 1 ? args[1] : "g27-input-capture.txt";
    Console.WriteLine($"Reading from {idev!.GetFriendlyName()} (maxIn={ilen}). Perform the action sequence now. ~45s. Writing to {capPath}");
    var buf = new byte[ilen];
    byte[] latest = new byte[ilen];
    istream.ReadTimeout = 300;
    int samples = 0;
    using var cap = new StreamWriter(capPath, append: false);
    cap.WriteLine($"# G27 input SAMPLED every 150ms, maxIn={ilen} device={idev.GetFriendlyName()}");
    var clock = System.Diagnostics.Stopwatch.StartNew();
    long nextSample = 0;
    while (clock.Elapsed.TotalSeconds < 45)
    {
        int n;
        try { n = istream.Read(buf, 0, buf.Length); if (n > 0) Array.Copy(buf, latest, Math.Min(n, ilen)); }
        catch (TimeoutException) { /* keep last */ }
        if (clock.ElapsedMilliseconds >= nextSample)
        {
            cap.WriteLine($"[{clock.ElapsedMilliseconds,6}] " + string.Join(" ", latest.Select(x => x.ToString("X2"))));
            samples++;
            nextSample += 150;
        }
    }
    istream.Dispose();
    cap.Flush();
    Console.WriteLine($"dump complete. {samples} samples (150ms) written to {capPath}");
    return;
}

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
