using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using OpenG27.Core;
using Xunit;

namespace Core.Tests;

public class IRacingTelemetryTests
{
    private const int VarHeaderOffset = 112;
    private const int VarHeaderSize = 144;

    /// <summary>
    /// Builds a minimal irsdk shared-memory image: header, var headers, and two
    /// data buffers (buffer 1 has the higher tick, so it must be the one read).
    /// Each var is (name, type, value); every var gets 4 bytes in the buffer.
    /// </summary>
    private static byte[] BuildImage(int status, params (string Name, int Type, float Value)[] vars)
    {
        int bufLen = vars.Length * 4;
        int buf0 = VarHeaderOffset + vars.Length * VarHeaderSize;
        int buf1 = buf0 + bufLen;
        var mem = new byte[buf1 + bufLen];
        Span<byte> s = mem;

        BinaryPrimitives.WriteInt32LittleEndian(s[4..], status);
        BinaryPrimitives.WriteInt32LittleEndian(s[24..], vars.Length);
        BinaryPrimitives.WriteInt32LittleEndian(s[28..], VarHeaderOffset);
        BinaryPrimitives.WriteInt32LittleEndian(s[32..], 2);
        BinaryPrimitives.WriteInt32LittleEndian(s[36..], bufLen);
        BinaryPrimitives.WriteInt32LittleEndian(s[48..], 10);       // buf0 tick (stale)
        BinaryPrimitives.WriteInt32LittleEndian(s[52..], buf0);
        BinaryPrimitives.WriteInt32LittleEndian(s[64..], 11);       // buf1 tick (latest)
        BinaryPrimitives.WriteInt32LittleEndian(s[68..], buf1);

        for (int i = 0; i < vars.Length; i++)
        {
            int h = VarHeaderOffset + i * VarHeaderSize;
            BinaryPrimitives.WriteInt32LittleEndian(s[h..], vars[i].Type);
            BinaryPrimitives.WriteInt32LittleEndian(s[(h + 4)..], i * 4);
            BinaryPrimitives.WriteInt32LittleEndian(s[(h + 8)..], 1);
            Encoding.ASCII.GetBytes(vars[i].Name).CopyTo(s[(h + 16)..]);

            // Stale buffer holds garbage so reading the wrong one fails the test.
            BinaryPrimitives.WriteSingleLittleEndian(s[(buf0 + i * 4)..], -999f);
            if (vars[i].Type == 1)
                s[buf1 + i * 4] = (byte)(vars[i].Value != 0 ? 1 : 0);
            else
                BinaryPrimitives.WriteSingleLittleEndian(s[(buf1 + i * 4)..], vars[i].Value);
        }
        return mem;
    }

    [Fact]
    public void Decodes_signed_pct_torque_from_latest_buffer_while_on_track()
    {
        byte[] mem = BuildImage(1,
            ("RPM", 4, 6500f),
            ("SteeringWheelPctTorqueSign", 4, -0.42f),
            ("IsOnTrack", 1, 1),
            ("IsReplayPlaying", 1, 0));

        Assert.True(IRacingTelemetry.TryDecode(mem, out Wf2Telemetry t));
        Assert.Equal(-0.42f, t.FfbForce);
        Assert.Equal(6500, t.Rpm);
        Assert.True(t.PlayerInControl && t.PhysicsRunning);
    }

    [Fact]
    public void Falls_back_to_torque_over_max_force()
    {
        byte[] mem = BuildImage(1,
            ("SteeringWheelTorque", 4, 5f),
            ("SteeringWheelMaxForceNm", 4, 10f),
            ("IsOnTrack", 1, 1));

        Assert.True(IRacingTelemetry.TryDecode(mem, out Wf2Telemetry t));
        Assert.Equal(0.5f, t.FfbForce);
    }

    [Fact]
    public void Off_track_or_replay_clears_the_driving_gate()
    {
        byte[] offTrack = BuildImage(1, ("SteeringWheelPctTorqueSign", 4, 0.3f), ("IsOnTrack", 1, 0));
        byte[] replay = BuildImage(1, ("SteeringWheelPctTorqueSign", 4, 0.3f), ("IsOnTrack", 1, 1), ("IsReplayPlaying", 1, 1));

        Assert.True(IRacingTelemetry.TryDecode(offTrack, out Wf2Telemetry a));
        Assert.True(IRacingTelemetry.TryDecode(replay, out Wf2Telemetry b));
        Assert.False(a.PlayerInControl);
        Assert.False(b.PlayerInControl);
    }

    [Fact]
    public void Rejects_disconnected_missing_force_or_malformed_images()
    {
        Assert.False(IRacingTelemetry.TryDecode(BuildImage(0, ("SteeringWheelPctTorqueSign", 4, 0.3f)), out _));
        Assert.False(IRacingTelemetry.TryDecode(BuildImage(1, ("RPM", 4, 1000f)), out _));
        Assert.False(IRacingTelemetry.TryDecode(new byte[50], out _));

        byte[] badOffset = BuildImage(1, ("SteeringWheelPctTorqueSign", 4, 0.3f));
        BinaryPrimitives.WriteInt32LittleEndian(badOffset.AsSpan(24), 100_000); // numVars past the image
        Assert.False(IRacingTelemetry.TryDecode(badOffset, out _));
    }

    [Fact]
    public void IRacing_preset_uses_shared_memory_source()
    {
        GameProfile preset = GameProfilePresets.IRacing;

        Assert.Equal(TelemetryFormat.IRacing, preset.TelemetryFormat);
        Assert.True(preset.GameFfbEnabled);
        Assert.Contains(preset, GameProfilePresets.All);
        Assert.Equal("shared memory", TelemetryFormats.TransportLabel(preset.TelemetryFormat));
        using ITelemetrySource source = TelemetryFormats.CreateSource(preset.TelemetryFormat);
        Assert.IsType<IRacingTelemetry>(source);
    }

    [Fact]
    public void Waits_quietly_when_iRacing_is_not_running()
    {
        var statuses = new List<string>();
        using var source = new IRacingTelemetry();
        source.StatusChanged += m => { lock (statuses) statuses.Add(m); };

        source.Start();
        Assert.True(source.IsRunning);
        System.Threading.Thread.Sleep(1200); // at least one failed open + retry
        source.Stop();

        Assert.False(source.IsRunning);
        Assert.Equal(0, source.MainPacketCount);
        lock (statuses) Assert.DoesNotContain(statuses, m => m.Contains("error"));
    }
}
