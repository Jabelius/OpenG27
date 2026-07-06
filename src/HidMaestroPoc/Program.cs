// HIDMaestro proof-of-concept: create a virtual Logitech G27 (VID 0x046D /
// PID 0xC29B) purely in user mode and observe the HID PID 1.0 force-feedback
// packets that games send to it via HMController.OutputReceived.
//
// THIS IS A PROOF OF CONCEPT ONLY. It intentionally does not forward the
// received FFB packets to the real G27 via Lg4ffReports/HidSharp - it just
// proves that FFB commanded by a real game reaches this process. Wiring that
// up to the real wheel is the next phase.
//
// Discovered API (reflection-dumped from HIDMaestro.Core.dll v1.3.17; see
// hidmaestro-poc-report.md for the full dump):
//   HMContext ctx = new();
//   ctx.LoadDefaultProfiles();      // loads the 225 embedded profiles
//   ctx.InstallDriver();            // installs/refreshes the UMDF2 driver - needs admin
//   HMProfile profile = ctx.GetProfile("logitech-g27");   // built-in, exact
//                                                          // VID 0x046D/PID 0xC29B
//   HMController controller = ctx.CreateController(profile);
//   controller.OutputReceived += (HMController ctrl, HMOutputPacket pkt) => { ... };
//   controller.SubmitState(in state);    // drives axes/buttons (not FFB-related)
//   controller.Dispose(); ctx.Dispose();
//
// controller.OutputReceived is `Action<HMController, HMOutputPacket>`.
// HMOutputPacket { HMOutputSource Source; byte ReportId; ReadOnlyMemory<byte> Data; uint SeqNo }
// HMOutputSource is one of: HidOutput, HidFeature, XInput, HidFeatureRead.
// This is the RAW wire-format PID 1.0 report (Set Effect 0x11, Set Constant
// Force 0x15, Effect Operation 0x1A, Device Gain 0x1D, etc.) - exactly what
// pid.dll writes down to the "device". There's also a higher-level
// `controller.OutputDecoded` (EventHandler<HMOutputDecodedEventArgs>) that
// only fires for profiles declaring a data-driven `extendedOutputReport`
// block (used for Sony vendor blobs); the built-in "logitech-g27" profile
// does not declare one, so OutputReceived (raw bytes) is what we use here.

using System;
using System.Linq;
using System.Text;
using System.Threading;
using HIDMaestro;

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

using var ctx = new HMContext();

int loaded = ctx.LoadDefaultProfiles();
Console.WriteLine($"[1/4] Loaded {loaded} embedded HIDMaestro profiles.");

Console.WriteLine("[2/4] Installing/refreshing the HIDMaestro user-mode driver (needs admin)...");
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

// Prefer the built-in "logitech-g27" profile - it already carries the exact
// VID 0x046D / PID 0xC29B, a 133-byte descriptor sourced from GIMX EMUG27 +
// lgff_wheel_adapter, 900 degrees of rotation, and ForceFeedback = true.
var profile = ctx.GetProfile("logitech-g27");
if (profile is null)
{
    // Fallback path (documented, not expected to trigger): extract a
    // connected real G27's descriptor, or hand-build a minimal wheel profile
    // by VID/PID. Left here so the PoC degrades gracefully if a future
    // HIDMaestro release renames/removes the built-in profile.
    Console.WriteLine("      Built-in 'logitech-g27' profile not found; trying HMDeviceExtractor...");
    try
    {
        profile = HMDeviceExtractor.ExtractByVidPid(0x046D, 0xC29B);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"      ExtractByVidPid failed ({ex.Message}); building a minimal profile.");
    }

    profile ??= new HMProfileBuilder()
        .Id("g27-poc-fallback")
        .Name("Logitech G27 Racing Wheel (PoC fallback)")
        .Vid(0x046D).Pid(0xC29B)
        .ProductString("Logitech G27 Racing Wheel")
        .FromDescriptorBuilder(new HidDescriptorBuilder()
            .Joystick()
            .AddStick("Wheel", 14)
            .AddTrigger("Accelerator", 8)
            .AddTrigger("Brake", 8)
            .AddButtons(23)
            .AddHat()
            .AddPidFfbBlock())
        .Build();
}

Console.WriteLine($"[3/4] Using profile '{profile.Id}' - {profile.Name}");
Console.WriteLine($"      VID=0x{profile.VendorId:X4} PID=0x{profile.ProductId:X4} " +
                   $"buttons={profile.ButtonCount} axes={profile.AxisCount} ({string.Join(", ", profile.AvailableAxes)})");

using var controller = ctx.CreateController(profile);
Console.WriteLine("      Virtual controller created.");

int packetCount = 0;

// Raw PID 1.0 wire packets - this is the one that matters for this PoC.
controller.OutputReceived += (ctrl, packet) =>
{
    int n = Interlocked.Increment(ref packetCount);
    var bytes = packet.Data.Span;
    var hex = Convert.ToHexString(bytes);
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine(
        $"[FFB #{n}] source={packet.Source} reportId=0x{packet.ReportId:X2} " +
        $"seq={packet.SeqNo} len={bytes.Length}  bytes={hex}");
    Console.ResetColor();
};

// Higher-level decoded fields - won't fire for this profile (no
// extendedOutputReport declared), kept for completeness / future profiles.
controller.OutputDecoded += (sender, e) =>
{
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine(
        $"[Decoded] reportId=0x{e.ReportId:X2} crcValid={e.CrcValid} " +
        $"fields={{{string.Join(", ", e.Fields.Select(kv => $"{kv.Key}={kv.Value}"))}}}");
    Console.ResetColor();
};

// Push one neutral state so the descriptor has valid, centered initial
// values (wheel centered, pedals released) instead of all-zero raw bits.
var neutral = new HMGamepadState
{
    Axes = new System.Collections.Generic.Dictionary<HMAxis, float>
    {
        [HMAxis.X] = 0.5f,   // wheel center
        [HMAxis.Z] = 0.0f,   // accelerator released
        [HMAxis.Rz] = 0.0f,  // brake released
        [HMAxis.Y] = 0.0f,   // clutch released
    },
};
controller.SubmitState(in neutral);

Console.WriteLine();
Console.WriteLine("[4/4] Ready. This is what to check now:");
Console.WriteLine("      1. Open joy.cpl (Win+R -> joy.cpl) - a 'Logitech G27 Racing Wheel'");
Console.WriteLine("         should be listed, VID_046D&PID_C29B.");
Console.WriteLine("      2. Confirm Windows Memory Integrity (Core Isolation) is still ON");
Console.WriteLine("         (Windows Security -> Device security) - HIDMaestro should not");
Console.WriteLine("         have required disabling it.");
Console.WriteLine("      3. Launch a DirectInput racing game (or FFB test tool) and bind it");
Console.WriteLine("         to this new wheel. Force-feedback effects it sends will print");
Console.WriteLine("         below as '[FFB #n] ...' lines.");
Console.WriteLine();
Console.WriteLine("Press any key to remove the virtual controller and exit...");
Console.ReadKey(intercept: true);

Console.WriteLine($"Exiting. Total FFB/output packets observed: {packetCount}");
return 0;

static void PrintBanner()
{
    Console.WriteLine("=================================================================");
    Console.WriteLine(" OpenG27FFB - HIDMaestro Proof of Concept");
    Console.WriteLine(" Virtual Logitech G27 (VID 0x046D / PID 0xC29B), pure user mode");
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
