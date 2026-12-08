using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;

namespace OpenG27.Core;

/// <summary>Decodes one frame from a game's primary (and optional secondary) shared-memory view.</summary>
public delegate bool SharedMemoryDecoder(ReadOnlySpan<byte> primary, ReadOnlySpan<byte> secondary, out Wf2Telemetry telemetry);

/// <summary>
/// Polls a game's shared-memory telemetry and raises a frame whenever it
/// changes, for the Game-FFB path. A paused or closed game stops changing, so
/// the App sees it go stale and centers the wheel. Factory methods cover the
/// games that publish their own FFB output: Assetto Corsa / ACC, rFactor 2
/// (via rF2SharedMemoryMapPlugin) and Le Mans Ultimate, plus a synthetic force for
/// Project CARS 2 / AMS2, which publish none.
/// </summary>
public sealed class SharedMemoryTelemetry : ITelemetrySource
{
    /// <summary>IN_RACE | PHYSICS_RUNNING | CONTROL_PLAYER — the Wf2Telemetry bits the Game-FFB gate checks.</summary>
    public const ushort DrivingFlags = (1 << 0) | (1 << 2) | (1 << 3);

    private readonly string _gameName;
    private readonly string _primaryMap;
    private readonly string? _secondaryMap;
    private readonly SharedMemoryDecoder _decode;
    private readonly int _primaryCaptureBytes;
    private readonly int _secondaryCaptureBytes;

    private Thread? _thread;
    private volatile bool _running;
    private long _packetCount;
    private long _mainCount;

    // Owned by the loop thread only.
    private MemoryMappedFile? _primaryFile, _secondaryFile;
    private MemoryMappedViewAccessor? _primary, _secondary;

    /// <param name="primaryCaptureBytes">Bytes of the primary map <see cref="CaptureRaw"/> saves — only what the decoder needs, so bug-report dumps carry no driver names or paths.</param>
    public SharedMemoryTelemetry(string gameName, string primaryMap, string? secondaryMap, SharedMemoryDecoder decode,
        int primaryCaptureBytes, int secondaryCaptureBytes = 0)
    {
        _gameName = gameName;
        _primaryMap = primaryMap;
        _secondaryMap = secondaryMap;
        _decode = decode;
        _primaryCaptureBytes = primaryCaptureBytes;
        _secondaryCaptureBytes = secondaryCaptureBytes;
    }

    public event Action<Wf2Telemetry>? MainReceived;
    public event Action<string>? StatusChanged;

    public bool IsRunning { get; private set; }
    public long PacketCount => Interlocked.Read(ref _packetCount);
    public long MainPacketCount => Interlocked.Read(ref _mainCount);

    // ---- Game definitions --------------------------------------------------

    public const string AcPhysicsMap = @"Local\acpmf_physics";
    public const string AcGraphicsMap = @"Local\acpmf_graphics";
    public const string Rf2FfbMap = "$rFactor2SMMP_ForceFeedback$";
    public const string Rf2ExtendedMap = "$rFactor2SMMP_Extended$";
    public const string LmuMap = "LMU_Data";
    public const string Pcars2Map = "$pcars2$";

    // Kunos SPageFilePhysics (pack 4): rpms @20, finalFF @308. SPageFileGraphic: status @4 (2 = LIVE).
    private const int AcRpmOffset = 20, AcFinalFfOffset = 308, AcStatusOffset = 4, AcStatusLive = 2;

    // rF2 plugin buffers start with an 8-byte version block. FFB: double mForceValue @8.
    // Extended: mInRealtimeFC @8256 (offsetof 8248 + 8, computed with g++ from rF2State.h).
    private const int Rf2ForceOffset = 8, Rf2InRealtimeOffset = 8256;

    // LMU SharedMemoryObjectOut.generic (pack 4): FFBTorque float @68, appInfo.mOptionsLocation @96 (3 = on track).
    private const int LmuFfbOffset = 68, LmuOptionsLocationOffset = 96, LmuOnTrack = 3;

    // PCARS2 / AMS2 SharedMemory.h (v9 and v13 identical here, offsetof via g++): mVersion @0, mGameState @8
    // (2 = INGAME_PLAYING), mRpm @6852, mMaxRPM @6856, mLocalAcceleration[3] @6956 (X = lateral), mSequenceNumber @7320.
    private const int Pc2GameStateOffset = 8, Pc2Playing = 2, Pc2RpmOffset = 6852, Pc2MaxRpmOffset = 6856,
        Pc2LateralAccelOffset = 6956, Pc2SequenceOffset = 7320, Pc2MinVersion = 9;

    /// <summary>Lateral acceleration (m/s²) that maps to full synthetic force: 2 g.</summary>
    public const float Pc2FullScaleAccel = 2f * 9.81f;

    public static SharedMemoryTelemetry AssettoCorsa() =>
        new("Assetto Corsa", AcPhysicsMap, AcGraphicsMap, DecodeAssettoCorsa, 4096, AcStatusOffset + 4);

    public static SharedMemoryTelemetry RFactor2() =>
        new("rFactor 2", Rf2FfbMap, Rf2ExtendedMap, DecodeRFactor2, Rf2ForceOffset + 8, Rf2InRealtimeOffset + 1);

    public static SharedMemoryTelemetry ProjectCars2() =>
        new("Project CARS 2 / AMS2", Pcars2Map, null, DecodeProjectCars2, Pc2SequenceOffset + 4);

    public static SharedMemoryTelemetry LeMansUltimate() =>
        new("Le Mans Ultimate", LmuMap, null, DecodeLeMansUltimate, LmuOptionsLocationOffset + 1);

    /// <summary>Assetto Corsa / ACC: <c>finalFF</c> is the normalized force the game sends to the wheel.</summary>
    public static bool DecodeAssettoCorsa(ReadOnlySpan<byte> physics, ReadOnlySpan<byte> graphics, out Wf2Telemetry t)
    {
        t = default;
        if (physics.Length < AcFinalFfOffset + 4 || graphics.Length < AcStatusOffset + 4)
            return false;
        bool live = I32(graphics, AcStatusOffset) == AcStatusLive;
        t = new Wf2Telemetry(I32(physics, AcRpmOffset), 0, 0, 0, F32(physics, AcFinalFfOffset), true, live ? DrivingFlags : (ushort)0);
        return true;
    }

    /// <summary>rFactor 2: the plugin's ForceFeedback buffer is the value the game outputs to the wheel.</summary>
    public static bool DecodeRFactor2(ReadOnlySpan<byte> ffb, ReadOnlySpan<byte> extended, out Wf2Telemetry t)
    {
        t = default;
        if (ffb.Length < Rf2ForceOffset + 8 || extended.Length <= Rf2InRealtimeOffset)
            return false;
        float force = (float)BinaryPrimitives.ReadDoubleLittleEndian(ffb[Rf2ForceOffset..]);
        bool realtime = extended[Rf2InRealtimeOffset] != 0;
        t = new Wf2Telemetry(0, 0, 0, 0, force, true, realtime ? DrivingFlags : (ushort)0);
        return true;
    }

    /// <summary>
    /// Project CARS 2 / Automobilista 2 publish no FFB value, so this is a SYNTHETIC force: the car's lateral
    /// acceleration (cornering load ≈ front tyres' self-aligning pull), 2 g = full force. Centering on straights
    /// comes from the profile's autocenter spring. Odd mSequenceNumber = game mid-write → frame skipped.
    /// </summary>
    public static bool DecodeProjectCars2(ReadOnlySpan<byte> mem, ReadOnlySpan<byte> _, out Wf2Telemetry t)
    {
        t = default;
        if (mem.Length < Pc2SequenceOffset + 4 || I32(mem, 0) < Pc2MinVersion || (I32(mem, Pc2SequenceOffset) & 1) != 0)
            return false;
        bool playing = I32(mem, Pc2GameStateOffset) == Pc2Playing;
        float force = Math.Clamp(-F32(mem, Pc2LateralAccelOffset) / Pc2FullScaleAccel, -1f, 1f);
        int maxRpm = (int)F32(mem, Pc2MaxRpmOffset);
        t = new Wf2Telemetry((int)F32(mem, Pc2RpmOffset), maxRpm, maxRpm, 0, force, true, playing ? DrivingFlags : (ushort)0);
        return true;
    }

    /// <summary>Le Mans Ultimate built-in shared memory: <c>FFBTorque</c> while on track.</summary>
    public static bool DecodeLeMansUltimate(ReadOnlySpan<byte> mem, ReadOnlySpan<byte> _, out Wf2Telemetry t)
    {
        t = default;
        if (mem.Length <= LmuOptionsLocationOffset)
            return false;
        bool onTrack = mem[LmuOptionsLocationOffset] == LmuOnTrack;
        t = new Wf2Telemetry(0, 0, 0, 0, F32(mem, LmuFfbOffset), true, onTrack ? DrivingFlags : (ushort)0);
        return true;
    }

    // ---- Lifecycle ---------------------------------------------------------

    public void Start()
    {
        Stop();
        _running = true;
        IsRunning = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = $"{_gameName}-Telemetry" };
        _thread.Start();
        StatusChanged?.Invoke($"{_gameName} telemetry: waiting for the game...");
    }

    public void Stop()
    {
        _running = false;
        IsRunning = false;
        try { _thread?.Join(1500); } catch { /* best effort */ }
        _thread = null;
    }

    public void Dispose() => Stop();

    public IReadOnlyDictionary<string, byte[]> CaptureRaw()
    {
        var raw = new Dictionary<string, byte[]>();
        if (Snapshot(_primaryMap, _primaryCaptureBytes) is { } a) raw[SafeName(_primaryMap)] = a;
        if (_secondaryMap is not null && Snapshot(_secondaryMap, _secondaryCaptureBytes) is { } b) raw[SafeName(_secondaryMap)] = b;
        return raw;
    }

    /// <summary>Copies the first <paramref name="maxBytes"/> of a named map, or null if the game isn't running.</summary>
    public static byte[]? Snapshot(string mapName, int maxBytes)
    {
        try
        {
            using var map = MemoryMappedFile.OpenExisting(mapName, MemoryMappedFileRights.Read);
            using var stream = map.CreateViewStream(0, 0, MemoryMappedFileAccess.Read);
            var bytes = new byte[Math.Min(maxBytes, stream.Length)];
            stream.ReadExactly(bytes);
            return bytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string SafeName(string mapName) => mapName.Replace(@"Local\", "").Trim('$') + ".bin";

    private void Loop()
    {
        Wf2Telemetry last = default;
        bool haveLast = false;
        while (_running)
        {
            try
            {
                if (_primary is null && !TryOpen())
                {
                    Thread.Sleep(1000); // game not running yet
                    continue;
                }

                Thread.Sleep(2); // ~64 Hz with the default Windows timer; the UI consumes at ~30 Hz
                if (!TryReadLive(out Wf2Telemetry data))
                    continue;

                Interlocked.Increment(ref _packetCount);
                if (haveLast && data.FfbForce.Equals(last.FfbForce) && data.PlayerStatusFlags == last.PlayerStatusFlags && data.Rpm == last.Rpm)
                    continue; // unchanged: paused/menus go stale and the App centers the wheel
                last = data;
                haveLast = true;
                Interlocked.Increment(ref _mainCount);
                MainReceived?.Invoke(data);
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"{_gameName} telemetry error: {ex.Message}");
                CloseMaps();
                Thread.Sleep(1000);
            }
        }
        CloseMaps();
    }

    private bool TryOpen()
    {
        try
        {
            _primaryFile = MemoryMappedFile.OpenExisting(_primaryMap, MemoryMappedFileRights.Read);
            _primary = _primaryFile.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            if (_secondaryMap is not null)
            {
                _secondaryFile = MemoryMappedFile.OpenExisting(_secondaryMap, MemoryMappedFileRights.Read);
                _secondary = _secondaryFile.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            }
            StatusChanged?.Invoke($"{_gameName} telemetry: connected");
            return true;
        }
        catch (FileNotFoundException)
        {
            CloseMaps();
            return false;
        }
    }

    private void CloseMaps()
    {
        _primary?.Dispose();
        _secondary?.Dispose();
        _primaryFile?.Dispose();
        _secondaryFile?.Dispose();
        _primary = _secondary = null;
        _primaryFile = _secondaryFile = null;
    }

    private unsafe bool TryReadLive(out Wf2Telemetry data)
    {
        byte* p1 = null, p2 = null;
        var h1 = _primary!.SafeMemoryMappedViewHandle;
        var h2 = _secondary?.SafeMemoryMappedViewHandle;
        h1.AcquirePointer(ref p1);
        try
        {
            h2?.AcquirePointer(ref p2);
            try
            {
                var a = new ReadOnlySpan<byte>(p1 + _primary.PointerOffset, Length(_primary));
                var b = _secondary is null ? ReadOnlySpan<byte>.Empty : new ReadOnlySpan<byte>(p2 + _secondary.PointerOffset, Length(_secondary));
                return _decode(a, b, out data);
            }
            finally
            {
                if (p2 != null) h2!.ReleasePointer();
            }
        }
        finally
        {
            h1.ReleasePointer();
        }
    }

    private static int Length(MemoryMappedViewAccessor view) => (int)Math.Min(int.MaxValue, view.Capacity);
    private static int I32(ReadOnlySpan<byte> s, int offset) => BinaryPrimitives.ReadInt32LittleEndian(s[offset..]);
    private static float F32(ReadOnlySpan<byte> s, int offset) => BinaryPrimitives.ReadSingleLittleEndian(s[offset..]);
}
