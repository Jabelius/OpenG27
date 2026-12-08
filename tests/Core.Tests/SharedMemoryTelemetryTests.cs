using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using OpenG27.Core;
using Xunit;

namespace Core.Tests;

// Offsets mirror the public SDK headers (Kunos SharedFileOut, rF2State.h,
// LMU SharedMemoryInterface); see SharedMemoryTelemetry for the derivation.
public class SharedMemoryTelemetryTests
{
    [Fact]
    public void AssettoCorsa_reads_finalFF_and_rpm_and_gates_on_live_status()
    {
        var physics = new byte[800];
        BinaryPrimitives.WriteInt32LittleEndian(physics.AsSpan(20), 7200);
        BinaryPrimitives.WriteSingleLittleEndian(physics.AsSpan(308), 0.35f);
        var graphics = new byte[16];
        BinaryPrimitives.WriteInt32LittleEndian(graphics.AsSpan(4), 2); // AC_LIVE

        Assert.True(SharedMemoryTelemetry.DecodeAssettoCorsa(physics, graphics, out Wf2Telemetry live));
        Assert.Equal(0.35f, live.FfbForce);
        Assert.Equal(7200, live.Rpm);
        Assert.True(live.PlayerInControl && live.PhysicsRunning);

        BinaryPrimitives.WriteInt32LittleEndian(graphics.AsSpan(4), 3); // AC_PAUSE
        Assert.True(SharedMemoryTelemetry.DecodeAssettoCorsa(physics, graphics, out Wf2Telemetry paused));
        Assert.False(paused.PlayerInControl);

        Assert.False(SharedMemoryTelemetry.DecodeAssettoCorsa(new byte[300], graphics, out _));
    }

    [Fact]
    public void RFactor2_reads_plugin_ffb_double_and_gates_on_realtime()
    {
        var ffb = new byte[16];
        BinaryPrimitives.WriteDoubleLittleEndian(ffb.AsSpan(8), -0.6);
        var extended = new byte[9000];
        extended[8256] = 1;

        Assert.True(SharedMemoryTelemetry.DecodeRFactor2(ffb, extended, out Wf2Telemetry t));
        Assert.Equal(-0.6f, t.FfbForce);
        Assert.True(t.PlayerInControl);

        extended[8256] = 0; // back at the monitor
        Assert.True(SharedMemoryTelemetry.DecodeRFactor2(ffb, extended, out Wf2Telemetry monitor));
        Assert.False(monitor.PlayerInControl);

        Assert.False(SharedMemoryTelemetry.DecodeRFactor2(ffb, new byte[8256], out _));
    }

    [Fact]
    public void LeMansUltimate_reads_FFBTorque_and_gates_on_track()
    {
        var mem = new byte[400];
        BinaryPrimitives.WriteSingleLittleEndian(mem.AsSpan(68), 0.8f);
        mem[96] = 3; // on track

        Assert.True(SharedMemoryTelemetry.DecodeLeMansUltimate(mem, default, out Wf2Telemetry t));
        Assert.Equal(0.8f, t.FfbForce);
        Assert.True(t.PlayerInControl);

        mem[96] = 2; // monitor
        Assert.True(SharedMemoryTelemetry.DecodeLeMansUltimate(mem, default, out Wf2Telemetry m));
        Assert.False(m.PlayerInControl);
    }

    [Fact]
    public void ProjectCars2_synthesizes_force_from_lateral_accel_and_gates_on_playing()
    {
        var mem = new byte[7324];
        BinaryPrimitives.WriteInt32LittleEndian(mem, 13);                    // mVersion (AMS2)
        BinaryPrimitives.WriteInt32LittleEndian(mem.AsSpan(8), 2);           // GAME_INGAME_PLAYING
        BinaryPrimitives.WriteSingleLittleEndian(mem.AsSpan(6852), 6500f);   // mRpm
        BinaryPrimitives.WriteSingleLittleEndian(mem.AsSpan(6856), 8000f);   // mMaxRPM
        BinaryPrimitives.WriteSingleLittleEndian(mem.AsSpan(6956), 9.81f);   // 1 g lateral

        Assert.True(SharedMemoryTelemetry.DecodeProjectCars2(mem, default, out Wf2Telemetry t));
        Assert.Equal(-0.5f, t.FfbForce, 3);
        Assert.Equal(6500, t.Rpm);
        Assert.Equal(8000, t.RpmMax);
        Assert.True(t.PlayerInControl && t.PhysicsRunning);

        BinaryPrimitives.WriteSingleLittleEndian(mem.AsSpan(6956), -40f);    // beyond 2 g clamps
        Assert.True(SharedMemoryTelemetry.DecodeProjectCars2(mem, default, out Wf2Telemetry hard));
        Assert.Equal(1f, hard.FfbForce);

        BinaryPrimitives.WriteInt32LittleEndian(mem.AsSpan(8), 3);           // paused
        Assert.True(SharedMemoryTelemetry.DecodeProjectCars2(mem, default, out Wf2Telemetry paused));
        Assert.False(paused.PlayerInControl);

        BinaryPrimitives.WriteInt32LittleEndian(mem.AsSpan(7320), 5);        // odd sequence = mid-write
        Assert.False(SharedMemoryTelemetry.DecodeProjectCars2(mem, default, out _));
        BinaryPrimitives.WriteInt32LittleEndian(mem.AsSpan(7320), 6);
        BinaryPrimitives.WriteInt32LittleEndian(mem, 5);                     // pre-PCARS2 layout
        Assert.False(SharedMemoryTelemetry.DecodeProjectCars2(mem, default, out _));
        Assert.False(SharedMemoryTelemetry.DecodeProjectCars2(new byte[7000], default, out _));
    }

    [Theory]
    [InlineData(TelemetryFormat.ProjectCars2)]
    [InlineData(TelemetryFormat.AssettoCorsa)]
    [InlineData(TelemetryFormat.RFactor2)]
    [InlineData(TelemetryFormat.LeMansUltimate)]
    public void Formats_create_a_shared_memory_source_that_waits_quietly(TelemetryFormat format)
    {
        Assert.Equal("shared memory", TelemetryFormats.TransportLabel(format));
        using ITelemetrySource source = TelemetryFormats.CreateSource(format);
        Assert.IsType<SharedMemoryTelemetry>(source);

        var statuses = new List<string>();
        source.StatusChanged += m => { lock (statuses) statuses.Add(m); };
        source.Start();
        System.Threading.Thread.Sleep(300);
        source.Stop();

        Assert.Equal(0, source.MainPacketCount);
        Assert.Empty(source.CaptureRaw()); // game not running → nothing to dump
        lock (statuses) Assert.DoesNotContain(statuses, m => m.Contains("error"));
    }

    [Fact]
    public void Every_preset_has_a_telemetry_format_and_unique_name()
    {
        var presets = GameProfilePresets.All;
        Assert.Equal(12, presets.Count);
        Assert.All(presets, p => Assert.True(p.IsTelemetryCapable && p.GameFfbEnabled));
        Assert.Equal(presets.Count, presets.Select(p => p.Name).Distinct().Count());
    }

    [Fact]
    public void Recorder_writes_zip_with_frames_info_and_raw()
    {
        var recorder = new TelemetryRecorder();
        recorder.Add(new Wf2Telemetry(5000, 0, 0, 0, 0.25f, true, SharedMemoryTelemetry.DrivingFlags));
        recorder.Add(new Wf2Telemetry(5100, 0, 0, 0, -0.5f, true, 0));

        string dir = Path.Combine(Path.GetTempPath(), "OpenG27-rec-test-" + Guid.NewGuid());
        try
        {
            string zipPath = recorder.WriteZip(dir, "cap", new Dictionary<string, byte[]> { ["map.bin"] = new byte[] { 1, 2, 3 } }, "info");

            using ZipArchive zip = ZipFile.OpenRead(zipPath);
            Assert.Equal(new[] { "frames.csv", "info.txt", "map.bin" }, zip.Entries.Select(e => e.Name).ToArray());
            string[] lines = new StreamReader(zip.GetEntry("frames.csv")!.Open()).ReadToEnd().Trim().Split('\n');
            Assert.Equal(3, lines.Length); // header + 2 frames
            Assert.EndsWith(",0.25,5000,1,1,13", lines[1]);
            Assert.EndsWith(",-0.5,5100,0,0,0", lines[2]);
            Assert.Equal(2, recorder.FrameCount);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
