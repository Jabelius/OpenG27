using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OpenG27.Core;

/// <summary>
/// Collects decoded telemetry frames for a short recording and writes them,
/// with raw shared-memory snapshots and an info text, into one zip a user can
/// attach to a GitHub issue — so games can be supported and debugged without
/// the developer owning them. <see cref="Add"/> is safe to call from the
/// telemetry source's background thread.
/// </summary>
public sealed class TelemetryRecorder
{
    /// <summary>%APPDATA%\OpenG27\captures.</summary>
    public static string DefaultDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenG27", "captures");

    private readonly object _lock = new();
    private readonly StringBuilder _csv = new("elapsed_ms,ffb_force,rpm,player_in_control,physics_running,status_flags\n");
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public int FrameCount { get; private set; }

    public void Add(Wf2Telemetry t)
    {
        lock (_lock)
        {
            _csv.Append(CultureInfo.InvariantCulture,
                $"{_clock.ElapsedMilliseconds},{t.FfbForce:R},{t.Rpm},{(t.PlayerInControl ? 1 : 0)},{(t.PhysicsRunning ? 1 : 0)},{t.PlayerStatusFlags}\n");
            FrameCount++;
        }
    }

    /// <summary>Writes <c>&lt;directory&gt;/&lt;name&gt;.zip</c> with frames.csv, info.txt and each raw snapshot; returns its path.</summary>
    public string WriteZip(string directory, string name, IReadOnlyDictionary<string, byte[]> raw, string info)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{name}.zip");
        string csv;
        lock (_lock) csv = _csv.ToString();

        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        AddEntry(zip, "frames.csv", Encoding.UTF8.GetBytes(csv));
        AddEntry(zip, "info.txt", Encoding.UTF8.GetBytes(info));
        foreach (var (entry, bytes) in raw)
            AddEntry(zip, entry, bytes);
        return path;
    }

    private static void AddEntry(ZipArchive zip, string name, byte[] bytes)
    {
        using Stream s = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        s.Write(bytes);
    }
}
