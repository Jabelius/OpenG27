using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;

namespace OpenG27.Core;

/// <summary>
/// Reads iRacing's live telemetry from its shared-memory SDK ("irsdk") and
/// raises <see cref="MainReceived"/> once per sim tick (~60 Hz). The driverless
/// G27 exposes no FFB device, so iRacing can't send it forces directly — but it
/// publishes the steering-shaft torque in telemetry, which the existing
/// Game-FFB path streams to the wheel as constant force (same as Wreckfest 2).
/// Layout per iRacing's <c>irsdk_defines.h</c>.
/// </summary>
public sealed class IRacingTelemetry : ITelemetrySource
{
    public const string MapName = @"Local\IRSDKMemMapFileName";
    public const string DataValidEventName = @"Local\IRSDKDataValidEvent";

    private const int StatusConnected = 1;
    private const int HeaderSize = 48 + 4 * 16; // irsdk_header incl. varBuf[4]
    private const int VarHeaderSize = 144;      // irsdk_varHeader
    private const int VarTypeBool = 1;
    private const int VarTypeFloat = 4;


    private Thread? _thread;
    private volatile bool _running;
    private long _packetCount;
    private long _mainCount;

    // Owned by the loop thread only.
    private MemoryMappedFile? _map;
    private MemoryMappedViewAccessor? _view;
    private EventWaitHandle? _dataValid;

    public event Action<Wf2Telemetry>? MainReceived;
    public event Action<string>? StatusChanged;

    public bool IsRunning { get; private set; }
    public long PacketCount => Interlocked.Read(ref _packetCount);
    public long MainPacketCount => Interlocked.Read(ref _mainCount);

    public void Start()
    {
        Stop();
        _running = true;
        IsRunning = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "iRacing-Telemetry" };
        _thread.Start();
        StatusChanged?.Invoke("iRacing telemetry: waiting for iRacing...");
    }

    public void Stop()
    {
        _running = false;
        IsRunning = false;
        try { _thread?.Join(1500); } catch { /* best effort */ }
        _thread = null;
    }

    public void Dispose() => Stop();

    /// <summary>The whole irsdk map with the session-info YAML (driver names, user IDs) zeroed.</summary>
    public IReadOnlyDictionary<string, byte[]> CaptureRaw()
    {
        var raw = new Dictionary<string, byte[]>();
        if (SharedMemoryTelemetry.Snapshot(MapName, int.MaxValue) is not { Length: >= HeaderSize } mem)
            return raw;
        int len = I32(mem, 16), offset = I32(mem, 20);
        if (offset >= 0 && len >= 0 && (long)offset + len <= mem.Length)
            mem.AsSpan(offset, len).Clear();
        else
            mem.AsSpan(HeaderSize).Clear(); // malformed header: keep only the header
        raw["irsdk.bin"] = mem;
        return raw;
    }

    private void Loop()
    {
        while (_running)
        {
            try
            {
                if (_view is null && !TryOpen())
                {
                    Thread.Sleep(1000); // iRacing not running yet
                    continue;
                }

                if (!_dataValid!.WaitOne(300))
                    continue; // no new tick (menus, iRacing closed)

                Interlocked.Increment(ref _packetCount);
                if (TryReadLive(out Wf2Telemetry data))
                {
                    Interlocked.Increment(ref _mainCount);
                    MainReceived?.Invoke(data);
                }
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"iRacing telemetry error: {ex.Message}");
                CloseMap();
                Thread.Sleep(1000);
            }
        }
        CloseMap();
    }

    private bool TryOpen()
    {
        try
        {
            _map = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read);
            _view = _map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            _dataValid = EventWaitHandle.OpenExisting(DataValidEventName);
            StatusChanged?.Invoke("iRacing telemetry: connected to iRacing");
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or WaitHandleCannotBeOpenedException)
        {
            CloseMap();
            return false;
        }
    }

    private void CloseMap()
    {
        _dataValid?.Dispose();
        _view?.Dispose();
        _map?.Dispose();
        _dataValid = null;
        _view = null;
        _map = null;
    }

    private unsafe bool TryReadLive(out Wf2Telemetry data)
    {
        byte* p = null;
        var handle = _view!.SafeMemoryMappedViewHandle;
        handle.AcquirePointer(ref p);
        try
        {
            var mem = new ReadOnlySpan<byte>(p + _view.PointerOffset, (int)Math.Min(int.MaxValue, _view.Capacity));
            return TryDecode(mem, out data);
        }
        finally
        {
            handle.ReleasePointer();
        }
    }

    /// <summary>
    /// Decodes the newest telemetry buffer from an irsdk shared-memory image.
    /// Force = <c>SteeringWheelPctTorqueSign</c> (signed fraction of the user's
    /// iRacing max force), falling back to <c>SteeringWheelTorque /
    /// SteeringWheelMaxForceNm</c>. Returns false if iRacing isn't connected,
    /// the image is malformed, no force var exists, or the buffer was rewritten
    /// mid-read.
    /// </summary>
    public static bool TryDecode(ReadOnlySpan<byte> mem, out Wf2Telemetry data)
    {
        data = default;
        if (mem.Length < HeaderSize || (I32(mem, 4) & StatusConnected) == 0)
            return false;

        int numVars = I32(mem, 24);
        int varHeaderOffset = I32(mem, 28);
        int numBuf = I32(mem, 32);
        if (numBuf is < 1 or > 4 || numVars < 0 || varHeaderOffset < 0
            || (long)varHeaderOffset + (long)numVars * VarHeaderSize > mem.Length)
            return false;

        int latest = 0;
        for (int i = 1; i < numBuf; i++)
            if (I32(mem, 48 + i * 16) > I32(mem, 48 + latest * 16))
                latest = i;
        int tick = I32(mem, 48 + latest * 16);
        int bufOffset = I32(mem, 48 + latest * 16 + 4);
        if (bufOffset < 0 || bufOffset > mem.Length)
            return false;

        ReadOnlySpan<byte> vars = mem.Slice(varHeaderOffset, numVars * VarHeaderSize);
        ReadOnlySpan<byte> buf = mem[bufOffset..];

        float force;
        if (ReadFloat(vars, buf, "SteeringWheelPctTorqueSign"u8) is { } pct)
            force = pct;
        else if (ReadFloat(vars, buf, "SteeringWheelTorque"u8) is { } nm
                 && ReadFloat(vars, buf, "SteeringWheelMaxForceNm"u8) is { } max && max > 0)
            force = nm / max;
        else
            return false;

        bool onTrack = ReadBool(vars, buf, "IsOnTrack"u8) == true
                       && ReadBool(vars, buf, "IsReplayPlaying"u8) != true;
        int rpm = (int)(ReadFloat(vars, buf, "RPM"u8) ?? 0);

        if (I32(mem, 48 + latest * 16) != tick)
            return false; // iRacing rewrote this buffer while we read it

        data = new Wf2Telemetry(rpm, 0, 0, 0, force, ffbEnabled: true, onTrack ? SharedMemoryTelemetry.DrivingFlags : (ushort)0);
        return true;
    }

    private static int I32(ReadOnlySpan<byte> s, int offset) => BinaryPrimitives.ReadInt32LittleEndian(s[offset..]);

    private static int FindVar(ReadOnlySpan<byte> vars, ReadOnlySpan<byte> name, out int type)
    {
        for (int o = 0; o + VarHeaderSize <= vars.Length; o += VarHeaderSize)
        {
            ReadOnlySpan<byte> field = vars.Slice(o + 16, 32);
            if (field.StartsWith(name) && (name.Length == 32 || field[name.Length] == 0))
            {
                type = I32(vars, o);
                return I32(vars, o + 4);
            }
        }
        type = -1;
        return -1;
    }

    private static float? ReadFloat(ReadOnlySpan<byte> vars, ReadOnlySpan<byte> buf, ReadOnlySpan<byte> name)
    {
        int off = FindVar(vars, name, out int type);
        if (off < 0 || type != VarTypeFloat || off + 4 > buf.Length) return null;
        return BinaryPrimitives.ReadSingleLittleEndian(buf[off..]);
    }

    private static bool? ReadBool(ReadOnlySpan<byte> vars, ReadOnlySpan<byte> buf, ReadOnlySpan<byte> name)
    {
        int off = FindVar(vars, name, out int type);
        if (off < 0 || type != VarTypeBool || off >= buf.Length) return null;
        return buf[off] != 0;
    }
}
