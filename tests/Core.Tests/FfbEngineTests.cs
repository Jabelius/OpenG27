using System;
using System.Collections.Generic;
using System.Threading;
using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class FfbEngineTests
{
    private sealed class FakeWheelTransport : IWheelTransport
    {
        public int MaxReport => 8;
        public List<byte[]> Writes { get; } = new();
        public void Write(byte[] report7) => Writes.Add((byte[])report7.Clone());
    }

    private sealed class FakeFfbSource : IFfbSource
    {
        private readonly ForceFrame _frame;

        public FakeFfbSource(ForceFrame frame) => _frame = frame;

        public bool StartCalled { get; private set; }
        public bool StopCalled { get; private set; }

        public void Start() => StartCalled = true;
        public void Stop() => StopCalled = true;

        public bool TryGetFrame(out ForceFrame f)
        {
            f = _frame;
            return true;
        }
    }

    // MaxSlewPerTick=1.0 so a single PumpOnce/SetForce call can reach full
    // deflection -- keeps assertions about "this one pump's write" simple.
    private static WheelOutput CreateWheelOutput(FakeWheelTransport transport)
        => new(transport, new WheelOutputOptions(MaxSlewPerTick: 1.0, WatchdogMs: 1000), () => 0);

    [Fact]
    public void PumpOnce_with_nonzero_source_frame_writes_non_center_force()
    {
        var transport = new FakeWheelTransport();
        var engine = new FfbEngine(CreateWheelOutput(transport));
        engine.SetSource(new FakeFfbSource(new ForceFrame(Constant: 0.5, Spring: 0, Damper: 0, Transient: 0)));

        engine.PumpOnce();

        Assert.NotEmpty(transport.Writes);
        byte last = transport.Writes[^1][2];
        Assert.NotEqual((byte)0x80, last);
    }

    [Fact]
    public void PumpOnce_ticks_wheel_output_even_without_a_source()
    {
        var transport = new FakeWheelTransport();
        var engine = new FfbEngine(CreateWheelOutput(transport));

        engine.PumpOnce();

        Assert.NotEmpty(transport.Writes);
        Assert.Equal((byte)0x80, transport.Writes[^1][2]);
    }

    [Fact]
    public void MasterGain_scales_the_resulting_force()
    {
        var transportFullGain = new FakeWheelTransport();
        var engineFullGain = new FfbEngine(CreateWheelOutput(transportFullGain)) { MasterGain = 1.0 };
        engineFullGain.SetSource(new FakeFfbSource(new ForceFrame(Constant: 0.5, Spring: 0, Damper: 0, Transient: 0)));
        engineFullGain.PumpOnce();
        int fullGainDelta = Math.Abs(transportFullGain.Writes[^1][2] - 0x80);

        var transportHalfGain = new FakeWheelTransport();
        var engineHalfGain = new FfbEngine(CreateWheelOutput(transportHalfGain)) { MasterGain = 0.5 };
        engineHalfGain.SetSource(new FakeFfbSource(new ForceFrame(Constant: 0.5, Spring: 0, Damper: 0, Transient: 0)));
        engineHalfGain.PumpOnce();
        int halfGainDelta = Math.Abs(transportHalfGain.Writes[^1][2] - 0x80);

        Assert.True(
            halfGainDelta < fullGainDelta,
            $"expected half-gain delta ({halfGainDelta}) < full-gain delta ({fullGainDelta})");
        Assert.True(halfGainDelta > 0, "half gain should still produce some deflection");
    }

    [Fact]
    public void Stop_centers_the_wheel_and_stops_the_source()
    {
        var transport = new FakeWheelTransport();
        var engine = new FfbEngine(CreateWheelOutput(transport));
        var source = new FakeFfbSource(new ForceFrame(Constant: 1.0, Spring: 0, Damper: 0, Transient: 0));
        engine.SetSource(source);

        engine.PumpOnce();
        Assert.NotEqual((byte)0x80, transport.Writes[^1][2]);

        engine.Stop();

        Assert.Equal((byte)0x80, transport.Writes[^1][2]);
        Assert.True(source.StopCalled);
    }

    [Fact]
    public void Start_and_Stop_on_the_real_thread_run_without_throwing_and_end_centered()
    {
        var transport = new FakeWheelTransport();
        var engine = new FfbEngine(CreateWheelOutput(transport));
        var source = new FakeFfbSource(new ForceFrame(Constant: 0.7, Spring: 0, Damper: 0, Transient: 0));
        engine.SetSource(source);

        var ex = Record.Exception(() =>
        {
            engine.Start();
            Thread.Sleep(50);
            engine.Stop();
        });

        Assert.Null(ex);
        Assert.True(source.StartCalled);
        Assert.True(source.StopCalled);
        Assert.NotEmpty(transport.Writes);
        Assert.Equal((byte)0x80, transport.Writes[^1][2]);
    }
}
