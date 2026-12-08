using System.Buffers.Binary;

namespace OpenG27.Core;

/// <summary>
/// UDP telemetry parsers for games that publish no FFB value. Each one produces a
/// SYNTHETIC force from the car's lateral acceleration (see <see cref="SyntheticForce"/>);
/// centering on straights comes from the profile's autocenter spring.
/// </summary>
public static class UdpGameTelemetry
{
    /// <summary>Lateral acceleration (m/s²) that maps to full synthetic force: 2 g.</summary>
    public const float FullScaleAccel = 2f * Gravity;

    private const float Gravity = 9.81f;

    /// <summary>Cornering load → signed force, 2 g = full scale. Sign is the game's axis; profiles expose Invert.</summary>
    public static float SyntheticForce(float lateralAccelMs2) => Math.Clamp(-lateralAccelMs2 / FullScaleAccel, -1f, 1f);

    /// <summary>
    /// Forza Horizon 4/5 and Forza Motorsport "Data Out" (Sled and Dash share the start): IsRaceOn s32 @0,
    /// EngineMaxRpm @8, EngineIdleRpm @12, CurrentEngineRpm @16, AccelerationX (local, m/s²) @20.
    /// </summary>
    public static bool TryParseForza(ReadOnlySpan<byte> d, out Wf2Telemetry t)
    {
        t = default;
        if (d.Length < 232) // Sled packet; Dash packets are longer
            return false;
        bool raceOn = I32(d, 0) != 0;
        int maxRpm = (int)F32(d, 8);
        t = new Wf2Telemetry((int)F32(d, 16), maxRpm, maxRpm, (int)F32(d, 12), SyntheticForce(F32(d, 20)), true,
            raceOn ? SharedMemoryTelemetry.DrivingFlags : (ushort)0);
        return true;
    }

    /// <summary>
    /// EA F1 23/24/25 Motion packet (id 0): 29-byte header (packetFormat u16 @0, packetId @6, playerCarIndex @27),
    /// then 22 × 60-byte CarMotionData with gForceLateral (g) @36. No pause flag: the listener's
    /// change-only mode lets a frozen (paused) feed go stale.
    /// </summary>
    public static bool TryParseF1(ReadOnlySpan<byte> d, out Wf2Telemetry t)
    {
        const int header = 29, carSize = 60, gLatOffset = 36;
        t = default;
        if (d.Length < header || BinaryPrimitives.ReadUInt16LittleEndian(d) < 2023 || d[6] != 0)
            return false;
        int car = header + d[27] * carSize;
        if (d[27] >= 22 || d.Length < car + carSize)
            return false;
        t = new Wf2Telemetry(0, 0, 0, 0, SyntheticForce(F32(d, car + gLatOffset) * Gravity), true, SharedMemoryTelemetry.DrivingFlags);
        return true;
    }

    /// <summary>
    /// DiRT Rally 2.0 "extradata=3" (264 bytes = 66 floats): g_force_lat (g) @136, rpm/10 @148,
    /// max_rpm/10 @252, idle_rpm/10 @256. Only streamed during a live stage.
    /// </summary>
    public static bool TryParseDirtRally2(ReadOnlySpan<byte> d, out Wf2Telemetry t)
    {
        t = default;
        if (d.Length < 264)
            return false;
        int maxRpm = (int)(F32(d, 252) * 10);
        t = new Wf2Telemetry((int)(F32(d, 148) * 10), maxRpm, maxRpm, (int)(F32(d, 256) * 10),
            SyntheticForce(F32(d, 136) * Gravity), true, SharedMemoryTelemetry.DrivingFlags);
        return true;
    }

    /// <summary>
    /// BeamNG.drive MotionSim ("BNG1"): 4-byte magic, then floats pos[3] @4, vel[3] @16, acc[3] @28
    /// (vehicle-local, gravity excluded; X = lateral).
    /// </summary>
    public static bool TryParseBeamNG(ReadOnlySpan<byte> d, out Wf2Telemetry t)
    {
        t = default;
        if (d.Length < 40 || !d[..4].SequenceEqual("BNG1"u8))
            return false;
        t = new Wf2Telemetry(0, 0, 0, 0, SyntheticForce(F32(d, 28)), true, SharedMemoryTelemetry.DrivingFlags);
        return true;
    }

    private static int I32(ReadOnlySpan<byte> s, int offset) => BinaryPrimitives.ReadInt32LittleEndian(s[offset..]);
    private static float F32(ReadOnlySpan<byte> s, int offset) => BinaryPrimitives.ReadSingleLittleEndian(s[offset..]);
}
