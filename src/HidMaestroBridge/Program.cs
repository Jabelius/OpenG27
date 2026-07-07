// OpenG27FFB - HIDMaestro bridge, Phase A: input feed + FFB capture only.
//
// Data flow:
//
//   REAL G27  --(HidSharp read loop, G27Device)-->  G27ReportParser.Parse
//             --(AxisCalibration/PedalCalibration, from ConfigStore)-->
//             normalized steering [-1,+1] / pedals [0,1]
//             --(HMGamepadState)--> ctrl.SubmitState()
//             --> VIRTUAL G27 (HIDMaestro) --> the game (e.g. Wreckfest 2)
//
//   Game --(HID PID 1.0 output reports: Set Effect, Set Constant Force, ...)-->
//        VIRTUAL G27 --(ctrl.OutputReceived)--> this process
//        --> appended to ffb-capture.log (repo root) + printed to console.
//
// Phase A deliberately does NOT translate any of the captured FFB back to
// the real wheel (see IWheelTransport/Lg4ffReports in OpenG27FFB.Core for
// the real-wheel FFB primitives that Phase B will use). This process only
// logs what the game sends, so the captured wire bytes can be analyzed
// before wiring up real force output.
//
// HMAxis mapping used for the built-in "logitech-g27" HIDMaestro profile
// (confirmed by reflecting HIDMaestro.Core.dll v1.3.17 and by inspecting
// the loaded profile's Layout at runtime - see bottom of this file /
// bridge-phaseA-report.md for the full dump):
//   profile.AvailableAxes = [X, Z, Rz, Y]
//   profile.Layout is HMWheelLayout:
//     Wheel:  Axis = HMAxis.X   (RotationDegrees = 900, ForceFeedback = true)
//     Pedals: Axis = HMAxis.Z   Role = Accelerator
//             Axis = HMAxis.Rz  Role = Brake
//             Axis = HMAxis.Y   Role = Clutch
//
// Float range (from HIDMaestro's README.md usage examples: "state.Axes[X] =
// 0.75f, Y = 0.4f // stick (0.5 = center)" for stick-family axes, and
// "Brake = 0.00f" for pedal/trigger-family axes at rest): stick-family axes
// (X here) are 0..1 with 0.5 = center; pedal/trigger-family axes (Z/Rz/Y
// here) are 0..1 with 0 = released, 1 = fully pressed. So:
//   HMAxis.X  (wheel)   = (steering[-1..+1] + 1) / 2   -> 0..1, 0.5 = center
//   HMAxis.Z  (accel)   = throttle[0..1]                -> as-is
//   HMAxis.Rz (brake)   = brake[0..1]                   -> as-is
//   HMAxis.Y  (clutch)  = clutch[0..1]                  -> as-is

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using HIDMaestro;
using OpenG27FFB.Core;

Console.OutputEncoding = Encoding.UTF8;

PrintBanner();

if (!IsRunningAsAdmin())
{
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine("WARNING: This process is not elevated. HMContext.InstallDriver()");
    Console.WriteLine("needs Administrator privileges to install/refresh the UMDF2 driver.");
    Console.WriteLine("Re-launch this exe from an elevated (Run as administrator) console.");
    Console.ResetColor();
    Console.WriteLine();
}

// Repo root is three levels up from bin\<Config>\<TFM>\HidMaestroBridge.exe
// (bin -> HidMaestroBridge -> src -> repo root); fall back to CWD if that
// heuristic ever misses (e.g. published as a standalone folder layout).
string logPath = ResolveLogPath();

var config = ConfigStore.Load();
Console.WriteLine($"[cfg] Loaded calibration from {ConfigStore.DefaultPath}");
Console.WriteLine($"      Steering: Left={config.Steering.Left} Center={config.Steering.Center} Right={config.Steering.Right}");
Console.WriteLine($"      Throttle: Rest={config.Throttle.Rest} Pressed={config.Throttle.Pressed}");
Console.WriteLine($"      Brake:    Rest={config.Brake.Rest} Pressed={config.Brake.Pressed}");
Console.WriteLine($"      Clutch:   Rest={config.Clutch.Rest} Pressed={config.Clutch.Pressed}");
Console.WriteLine($"      Deadzone: {config.Deadzone}");
Console.WriteLine();

using var ctx = new HMContext();

int loaded = ctx.LoadDefaultProfiles();
Console.WriteLine($"[1/5] Loaded {loaded} embedded HIDMaestro profiles.");

Console.WriteLine("[2/5] Installing/refreshing the HIDMaestro user-mode driver (needs admin)...");
try
{
    ctx.InstallDriver();
    Console.WriteLine("      Driver installed OK.");
}
catch (Exception ex)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"      InstallDriver failed: {ex.GetType().Name}: {ex.Message}");
    Console.WriteLine("      Make sure this console is running as Administrator, then retry.");
    Console.ResetColor();
    return 1;
}

var profile = ctx.GetProfile("logitech-g27")
    ?? throw new InvalidOperationException("Built-in 'logitech-g27' HIDMaestro profile not found.");

Console.WriteLine($"[3/5] Using profile '{profile.Id}' - {profile.Name}");
Console.WriteLine($"      VID=0x{profile.VendorId:X4} PID=0x{profile.ProductId:X4} " +
                   $"buttons={profile.ButtonCount} axes={profile.AxisCount} ({string.Join(", ", profile.AvailableAxes)})");

using var controller = ctx.CreateController(profile);
Console.WriteLine("      Virtual controller created.");

// ---- FFB capture (Phase A: log only, never forwarded to the real wheel) ----

long packetCount = 0;
var logLock = new object();

// Truncate/create a fresh log for this run; append during the run.
File.WriteAllText(logPath, $"# ffb-capture.log started {DateTime.UtcNow:O}Z{Environment.NewLine}");

controller.OutputReceived += (ctrl, packet) =>
{
    long n = Interlocked.Increment(ref packetCount);
    var bytes = packet.Data.Span;
    var hex = Convert.ToHexString(bytes);
    long ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    string line = $"{ms}\tsource={packet.Source}\treportId=0x{packet.ReportId:X2}\tseq={packet.SeqNo}\tlen={bytes.Length}\tdata={hex}";
    lock (logLock)
    {
        File.AppendAllText(logPath, line + Environment.NewLine);
    }

    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"[FFB #{n}] source={packet.Source} reportId=0x{packet.ReportId:X2} seq={packet.SeqNo} len={bytes.Length} bytes={hex}");
    Console.ResetColor();
};

Console.WriteLine($"[4/5] FFB capture armed -> {logPath}");

// ---- Real G27 input feed ----

using var device = new G27Device();
device.StatusChanged += (_, msg) => Console.WriteLine($"[g27] {msg}");
device.ReadError += (_, ex) =>
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"[g27] Read error: {ex.GetType().Name}: {ex.Message}");
    Console.ResetColor();
};

long inputCount = 0;

device.InputReportReceived += (_, report) =>
{
    if (report.Length < G27ReportParser.MinLength)
        return;

    G27RawState raw = G27ReportParser.Parse(report);

    double steer = config.Steering.Normalize(raw.Steering, config.Deadzone);   // -1..+1, 0 = center
    double throttle = config.Throttle.Normalize(raw.Throttle);                 // 0..1 (idx8, hardware-confirmed)
    double brake = config.Brake.Normalize(raw.Brake);                         // 0..1 (idx7)
    double clutch = config.Clutch.Normalize(raw.Clutch);                       // 0..1 (idx6)

    float wheel = (float)((steer + 1.0) / 2.0); // -1..+1 -> 0..1, 0.5 = center

    // The G27's pedal axes are inverted (rest = high, full press = low), and
    // HIDMaestro's "logitech-g27" profile mirrors that hardware convention on
    // the virtual device. Our PedalCalibration.Normalize already yields
    // 0 = released / 1 = pressed, so we must feed 1 - value; otherwise the game
    // reads pedals inverted (rest = 100%, full press = 0%), confirmed on WF2.
    var state = new HMGamepadState
    {
        Axes = new Dictionary<HMAxis, float>
        {
            [HMAxis.X] = Math.Clamp(wheel, 0f, 1f),
            [HMAxis.Z] = (float)Math.Clamp(1.0 - throttle, 0.0, 1.0),
            [HMAxis.Rz] = (float)Math.Clamp(1.0 - brake, 0.0, 1.0),
            [HMAxis.Y] = (float)Math.Clamp(1.0 - clutch, 0.0, 1.0),
        },
    };

    controller.SubmitState(in state);
    Interlocked.Increment(ref inputCount);
};

Console.WriteLine("[5/5] Connecting to the real G27 (native-mode switch; this blocks ~3s)...");
try
{
    device.Connect();
}
catch (Exception ex)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"      G27Device.Connect() failed: {ex.GetType().Name}: {ex.Message}");
    Console.WriteLine("      Check the real G27 is plugged in and not held by another process.");
    Console.ResetColor();
    return 1;
}

// Push one neutral state immediately so the virtual descriptor has valid,
// centered initial values before the first real input report arrives.
// Pedals released = 1.0 on the virtual device (inverted axis, see the feed
// loop above); steering centered = 0.5.
var neutral = new HMGamepadState
{
    Axes = new Dictionary<HMAxis, float>
    {
        [HMAxis.X] = 0.5f,
        [HMAxis.Z] = 1.0f,
        [HMAxis.Rz] = 1.0f,
        [HMAxis.Y] = 1.0f,
    },
};
controller.SubmitState(in neutral);

Console.WriteLine();
Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine("=================================================================");
Console.WriteLine(" Bridge running - drive in-game; FFB is being logged to:");
Console.WriteLine($"   {logPath}");
Console.WriteLine("=================================================================");
Console.ResetColor();
Console.WriteLine();
Console.WriteLine("Next steps:");
Console.WriteLine("  1. Open joy.cpl - a 'Logitech G27 Racing Wheel' should be listed.");
Console.WriteLine("  2. In Wreckfest 2, bind controls to that wheel (VID_046D&PID_C29B).");
Console.WriteLine("  3. Drive. Every FFB packet the game sends prints below as '[FFB #n] ...'.");
Console.WriteLine();
Console.WriteLine("Press Q to quit (relinquishes the virtual controller and stops the real G27 read loop)...");

while (true)
{
    var key = Console.ReadKey(intercept: true);
    if (key.Key is ConsoleKey.Q or ConsoleKey.Escape)
        break;
}

Console.WriteLine();
Console.WriteLine("Shutting down...");
device.Disconnect();
Console.WriteLine($"  Real G27 read loop stopped. Input reports forwarded: {Interlocked.Read(ref inputCount)}");
Console.WriteLine($"  Virtual controller will be disposed on exit. FFB packets captured: {Interlocked.Read(ref packetCount)}");
Console.WriteLine($"  Capture log: {logPath}");

return 0;

static void PrintBanner()
{
    Console.WriteLine("=================================================================");
    Console.WriteLine(" OpenG27FFB - HIDMaestro Bridge (Phase A: input feed + FFB logging)");
    Console.WriteLine(" Real G27 -> virtual Logitech G27 (VID 0x046D / PID 0xC29B)");
    Console.WriteLine(" via HIDMaestro v1.3.17 (https://github.com/hifihedgehog/HIDMaestro)");
    Console.WriteLine("=================================================================");
    Console.WriteLine();
}

static bool IsRunningAsAdmin()
{
    using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
    var principal = new System.Security.Principal.WindowsPrincipal(identity);
    return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
}

static string ResolveLogPath()
{
    const string FileName = "ffb-capture.log";

    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    for (int i = 0; i < 8 && dir is not null; i++)
    {
        if (File.Exists(Path.Combine(dir.FullName, "OpenG27FFB.sln")))
            return Path.Combine(dir.FullName, FileName);
        dir = dir.Parent;
    }

    // Fallback: current working directory.
    return Path.Combine(Environment.CurrentDirectory, FileName);
}
