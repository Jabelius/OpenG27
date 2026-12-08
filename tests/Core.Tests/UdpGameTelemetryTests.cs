using System;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using OpenG27.Core;
using Xunit;

namespace Core.Tests;

public class UdpGameTelemetryTests
{
    private static void F(byte[] b, int offset, float v) => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(offset), v);

    [Fact]
    public void Forza_reads_rpm_and_lateral_accel_and_gates_on_IsRaceOn()
    {
        var d = new byte[324]; // FH5 Dash size
        BinaryPrimitives.WriteInt32LittleEndian(d, 1);
        F(d, 8, 8000f); F(d, 12, 900f); F(d, 16, 5000f); F(d, 20, 9.81f);

        Assert.True(UdpGameTelemetry.TryParseForza(d, out Wf2Telemetry t));
        Assert.Equal(-0.5f, t.FfbForce, 3);
        Assert.Equal(5000, t.Rpm);
        Assert.Equal(8000, t.RpmMax);
        Assert.Equal(900, t.RpmIdle);
        Assert.True(t.PlayerInControl);

        BinaryPrimitives.WriteInt32LittleEndian(d, 0); // menu / paused
        Assert.True(UdpGameTelemetry.TryParseForza(d, out Wf2Telemetry off));
        Assert.False(off.PlayerInControl);
        Assert.False(UdpGameTelemetry.TryParseForza(new byte[100], out _));
    }

    [Fact]
    public void F1_reads_the_player_cars_lateral_g_from_motion_packets_only()
    {
        var d = new byte[29 + 22 * 60];
        BinaryPrimitives.WriteUInt16LittleEndian(d, 2025);
        d[27] = 3; // player car index
        F(d, 29 + 3 * 60 + 36, -1f); // 1 g the other way
        F(d, 29 + 0 * 60 + 36, 3f);  // another car — must be ignored

        Assert.True(UdpGameTelemetry.TryParseF1(d, out Wf2Telemetry t));
        Assert.Equal(0.5f, t.FfbForce, 3);
        Assert.True(t.PlayerInControl);

        d[6] = 6; // car telemetry packet, not motion
        Assert.False(UdpGameTelemetry.TryParseF1(d, out _));
        d[6] = 0; d[27] = 255; // spectating
        Assert.False(UdpGameTelemetry.TryParseF1(d, out _));
        d[27] = 3; BinaryPrimitives.WriteUInt16LittleEndian(d, 2022); // older header layout
        Assert.False(UdpGameTelemetry.TryParseF1(d, out _));
    }

    [Fact]
    public void DirtRally2_reads_extradata3_fields()
    {
        var d = new byte[264];
        F(d, 136, 2f); F(d, 148, 650f); F(d, 252, 800f); F(d, 256, 90f);

        Assert.True(UdpGameTelemetry.TryParseDirtRally2(d, out Wf2Telemetry t));
        Assert.Equal(-1f, t.FfbForce, 3);
        Assert.Equal(6500, t.Rpm);
        Assert.Equal(8000, t.RpmMax);
        Assert.Equal(900, t.RpmIdle);
        Assert.False(UdpGameTelemetry.TryParseDirtRally2(new byte[256], out _)); // extradata < 3
    }

    [Fact]
    public void BeamNG_needs_the_BNG1_magic_and_clamps()
    {
        var d = new byte[100];
        "BNG1"u8.CopyTo(d);
        F(d, 28, -50f);

        Assert.True(UdpGameTelemetry.TryParseBeamNG(d, out Wf2Telemetry t));
        Assert.Equal(1f, t.FfbForce);
        d[0] = (byte)'X';
        Assert.False(UdpGameTelemetry.TryParseBeamNG(d, out _));
    }

    [Fact]
    public void Udp_formats_have_ports_parsers_and_presets()
    {
        foreach (var f in new[] { TelemetryFormat.Forza, TelemetryFormat.F1, TelemetryFormat.DirtRally2, TelemetryFormat.BeamNG })
        {
            Assert.NotNull(TelemetryFormats.ParserFor(f));
            Assert.StartsWith("UDP ", TelemetryFormats.TransportLabel(f));
            using ITelemetrySource s = TelemetryFormats.CreateSource(f);
            Assert.IsType<TelemetryListener>(s);
            Assert.Contains(GameProfilePresets.All, p => p.TelemetryFormat == f);
        }
        Assert.Equal("UDP 23123", TelemetryFormats.TransportLabel(TelemetryFormat.WreckfestPino));
    }

    [Fact]
    public void Change_only_listener_drops_repeated_frames_so_a_paused_game_goes_stale()
    {
        int port;
        using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            port = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
        using var listener = new TelemetryListener(port, UdpGameTelemetry.TryParseBeamNG, raiseOnChangeOnly: true);
        int raised = 0;
        using var two = new CountdownEvent(2);
        listener.MainReceived += _ => { Interlocked.Increment(ref raised); two.Signal(); };
        listener.Start();

        var d = new byte[100];
        "BNG1"u8.CopyTo(d);
        F(d, 28, 3f);
        using var sender = new UdpClient();
        var to = new IPEndPoint(IPAddress.Loopback, port);
        sender.Send(d, d.Length, to);
        sender.Send(d, d.Length, to); // frozen (paused) frame
        F(d, 28, 4f);
        sender.Send(d, d.Length, to);

        Assert.True(two.Wait(TimeSpan.FromSeconds(5)));
        Thread.Sleep(100);
        Assert.Equal(2, Volatile.Read(ref raised));
        Assert.Equal(3, listener.PacketCount);
    }
}
