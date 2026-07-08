using System;
using System.IO;
using OpenG27.Core;
using Xunit;

namespace Core.Tests;

public class PinoTelemetryTests
{
    // Golden fixture: a REAL Wreckfest 2 Main packet captured live. Line 1 is a
    // human-readable header ("len=1218 rpm=1109 rpmMax=5600"), line 2 is the
    // full 1218-byte packet as hex. The expected field values below were also
    // independently confirmed by decoding the same bytes.
    private static byte[] LoadGoldenMainPacket()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "wf2-main-packet.hex");
        string[] lines = File.ReadAllLines(path);
        string hex = lines[1].Trim();
        return Convert.FromHexString(hex);
    }

    [Fact]
    public void TryParseMain_decodes_all_fields_from_the_golden_real_packet()
    {
        byte[] packet = LoadGoldenMainPacket();

        Assert.Equal(PinoTelemetry.MainPacketLength, packet.Length);

        bool ok = PinoTelemetry.TryParseMain(packet, out Wf2Telemetry data);

        Assert.True(ok);
        Assert.Equal(1109, data.Rpm);
        Assert.Equal(5600, data.RpmMax);
        Assert.Equal(5320, data.RpmRedline);
        Assert.Equal(800, data.RpmIdle);
        Assert.Equal(-0.07654980f, data.FfbForce, 5);
        Assert.False(data.FfbEnabled); // flags byte == 0 in this capture
        Assert.Equal(750, data.SteeringLockToLock);
        Assert.Equal(11, data.PlayerStatusFlags); // 0b01011 = IN_RACE|CAR_DRIVABLE|CONTROL_PLAYER
        Assert.True(data.PlayerInControl);
        Assert.False(data.AiInControl);
    }

    [Fact]
    public void TryParseMain_returns_false_when_datagram_too_short()
    {
        var tooShort = new byte[PinoTelemetry.MainPacketLength - 1];
        // Even with a valid signature, an under-length datagram must be rejected.
        BitConverterWriteSignature(tooShort);

        bool ok = PinoTelemetry.TryParseMain(tooShort, out Wf2Telemetry data);

        Assert.False(ok);
        Assert.Equal(default, data);
    }

    [Fact]
    public void TryParseMain_returns_false_on_wrong_signature()
    {
        byte[] packet = LoadGoldenMainPacket();
        packet[0] ^= 0xFF; // corrupt the signature

        bool ok = PinoTelemetry.TryParseMain(packet, out _);

        Assert.False(ok);
    }

    [Fact]
    public void TryParseMain_returns_false_on_non_main_packet_type()
    {
        byte[] packet = LoadGoldenMainPacket();
        packet[4] = 1; // PACKET_TYPE_PARTICIPANTS_LEADERBOARD, not Main

        bool ok = PinoTelemetry.TryParseMain(packet, out _);

        Assert.False(ok);
    }

    [Fact]
    public void TryParseMain_reads_ffbEnabled_flag_bit0()
    {
        byte[] packet = LoadGoldenMainPacket();
        packet[1092] |= 0x01; // set INPUT_FLAGS_FFB_ENABLED

        bool ok = PinoTelemetry.TryParseMain(packet, out Wf2Telemetry data);

        Assert.True(ok);
        Assert.True(data.FfbEnabled);
    }

    private static void BitConverterWriteSignature(byte[] buffer)
    {
        // Little-endian write of PinoTelemetry.Signature into bytes 0..3.
        uint sig = PinoTelemetry.Signature;
        buffer[0] = (byte)(sig & 0xFF);
        buffer[1] = (byte)((sig >> 8) & 0xFF);
        buffer[2] = (byte)((sig >> 16) & 0xFF);
        buffer[3] = (byte)((sig >> 24) & 0xFF);
    }
}
