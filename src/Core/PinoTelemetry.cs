using System.Buffers.Binary;

namespace OpenG27.Core;

/// <summary>
/// Pure decoder for Wreckfest 2's official "Pino" UDP telemetry (namespace
/// romu::GameTelemetry::Pino, <c>#pragma pack(1)</c>). Only the Main packet
/// (packetType 0) is parsed; all other packet types are ignored.
///
/// Byte offsets are taken from <c>TelemetryDataFormatPino.h</c> (Revision 5,
/// January 2026) and were independently confirmed against a real captured
/// Main packet (see the golden fixture in Core.Tests). Everything is
/// little-endian; the struct has no padding (pack 1), so these offsets are
/// exact byte positions into the datagram.
/// </summary>
public static class PinoTelemetry
{
    /// <summary>Header signature (Packet::Header.signature) — identifies a Pino packet.</summary>
    public const uint Signature = 1869769584;

    /// <summary>Total byte length of a Main packet — the only packet type this app decodes.</summary>
    public const int MainPacketLength = 1218;

    // ---- Verified offsets (little-endian, pack 1) --------------------------
    // Header (14 bytes): U32 signature @0, U8 packetType @4, U8 statusFlags @5,
    // S32 sessionTime @6, S32 raceTime @10.
    private const int OffsetSignature = 0;
    private const int OffsetPacketType = 4;

    // Car::Engine (within Main): S32 rpm/rpmMax/rpmRedline/rpmIdle.
    private const int OffsetRpm = 435;
    private const int OffsetRpmMax = 439;
    private const int OffsetRpmRedline = 443;
    private const int OffsetRpmIdle = 447;

    // Car::Chassis (within Main): S32 steeringWheelLockToLock, degrees.
    // Layout: Car::Full@350, Assists 8 -> Chassis@358, trackWidth[2]float=8 +
    // wheelBase float=4 -> steeringWheelLockToLock@370.
    private const int OffsetSteeringLockToLock = 370;

    // Player status bitfield (within Main): U16 PlayerStatusFlags. Bits:
    // IN_RACE=1<<0, CAR_DRIVABLE=1<<1, PHYSICS_RUNNING=1<<2,
    // CONTROL_PLAYER=1<<3, CONTROL_AI=1<<4.
    private const int OffsetPlayerStatusFlags = 1090;

    // InputExtended (within Main): U8 flags, float ffbForce.
    private const int OffsetInputFlags = 1092;
    private const int OffsetFfbForce = 1093;

    /// <summary>PacketType value for the Main packet (PACKET_TYPE_MAIN = 0).</summary>
    private const byte PacketTypeMain = 0;

    /// <summary>InputExtended.INPUT_FLAGS_FFB_ENABLED bit (bit0).</summary>
    private const byte InputFlagsFfbEnabled = 1 << 0;

    /// <summary>
    /// Attempts to decode a datagram as a Main packet. Returns true (and fills
    /// <paramref name="data"/>) only when the datagram is at least
    /// <see cref="MainPacketLength"/> bytes, its header signature matches
    /// <see cref="Signature"/>, and its packetType is Main (0). Any other
    /// datagram (too short, wrong signature, or a non-Main packet type) yields
    /// false and a default <paramref name="data"/>.
    /// </summary>
    public static bool TryParseMain(ReadOnlySpan<byte> datagram, out Wf2Telemetry data)
    {
        data = default;

        if (datagram.Length < MainPacketLength)
            return false;

        if (BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(OffsetSignature, 4)) != Signature)
            return false;

        if (datagram[OffsetPacketType] != PacketTypeMain)
            return false;

        int rpm = BinaryPrimitives.ReadInt32LittleEndian(datagram.Slice(OffsetRpm, 4));
        int rpmMax = BinaryPrimitives.ReadInt32LittleEndian(datagram.Slice(OffsetRpmMax, 4));
        int rpmRedline = BinaryPrimitives.ReadInt32LittleEndian(datagram.Slice(OffsetRpmRedline, 4));
        int rpmIdle = BinaryPrimitives.ReadInt32LittleEndian(datagram.Slice(OffsetRpmIdle, 4));
        float ffbForce = BinaryPrimitives.ReadSingleLittleEndian(datagram.Slice(OffsetFfbForce, 4));
        bool ffbEnabled = (datagram[OffsetInputFlags] & InputFlagsFfbEnabled) != 0;
        int steeringLockToLock = BinaryPrimitives.ReadInt32LittleEndian(datagram.Slice(OffsetSteeringLockToLock, 4));
        ushort playerStatusFlags = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(OffsetPlayerStatusFlags, 2));

        data = new Wf2Telemetry(rpm, rpmMax, rpmRedline, rpmIdle, ffbForce, ffbEnabled, steeringLockToLock, playerStatusFlags);
        return true;
    }
}
