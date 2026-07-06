using System;
using System.Collections.Generic;
using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class WheelOutputSafetyTests
{
    private sealed class FakeWheelTransport : IWheelTransport
    {
        public int MaxReport => 8;
        public List<byte[]> Writes { get; } = new();
        public void Write(byte[] report7) => Writes.Add((byte[])report7.Clone());
    }

    [Fact]
    public void SetForce_limits_change_per_call_to_slew_rate()
    {
        var transport = new FakeWheelTransport();
        long clockMs = 0;
        var options = new WheelOutputOptions(MaxSlewPerTick: 0.1, WatchdogMs: 1000);
        var output = new WheelOutput(transport, options, () => clockMs);

        byte previous = ForceMixer.ToWheelByte(0.0); // wheel starts centered (0x80)
        int maxByteDelta = (int)Math.Ceiling(options.MaxSlewPerTick * 0x7F) + 1; // +1 rounding slack

        // MaxSlewPerTick=0.1 needs 10 calls to ramp from 0 to full [-1,1] deflection.
        for (int i = 0; i < 12; i++)
        {
            clockMs += 10;
            output.SetForce(1.0); // repeatedly demand full deflection
            byte current = transport.Writes[^1][2]; // ConstantForce force byte
            int delta = Math.Abs(current - previous);
            Assert.True(delta <= maxByteDelta, $"call {i}: delta {delta} exceeded max {maxByteDelta}");
            previous = current;
        }

        // Enough calls should have ramped up to (near) full deflection.
        Assert.True(previous > 0x80 + 0x7F - 5, $"expected near-full force, got 0x{previous:X2}");
    }

    [Fact]
    public void Tick_forces_center_after_watchdog_elapses_without_update()
    {
        var transport = new FakeWheelTransport();
        long clockMs = 0;
        var options = new WheelOutputOptions(MaxSlewPerTick: 1.0, WatchdogMs: 100);
        var output = new WheelOutput(transport, options, () => clockMs);

        output.SetForce(1.0); // slew=1.0 => reaches full deflection in one call
        transport.Writes.Clear();

        clockMs += 150; // exceed watchdog with no further SetForce calls
        output.Tick();

        byte last = transport.Writes[^1][2];
        Assert.Equal(0x80, last);
    }

    [Fact]
    public void Tick_keeps_sending_center_while_watchdog_stays_tripped()
    {
        var transport = new FakeWheelTransport();
        long clockMs = 0;
        var options = new WheelOutputOptions(MaxSlewPerTick: 1.0, WatchdogMs: 100);
        var output = new WheelOutput(transport, options, () => clockMs);

        output.SetForce(1.0);
        clockMs += 150;
        output.Tick();
        transport.Writes.Clear();

        clockMs += 10; // still no SetForce call
        output.Tick();

        byte last = transport.Writes[^1][2];
        Assert.Equal(0x80, last);
    }

    [Fact]
    public void Panic_sends_stop_report_and_ends_at_center()
    {
        var transport = new FakeWheelTransport();
        long clockMs = 0;
        var options = new WheelOutputOptions(MaxSlewPerTick: 0.5, WatchdogMs: 1000);
        var output = new WheelOutput(transport, options, () => clockMs);

        output.SetForce(1.0);
        output.Panic();

        Assert.Contains(transport.Writes, w => w[0] == 0xF3 && w[1] == 0x00);
        byte last = transport.Writes[^1][2];
        Assert.Equal(0x80, last);
    }

    [Fact]
    public void Dispose_sends_stop_report_and_ends_at_center()
    {
        var transport = new FakeWheelTransport();
        long clockMs = 0;
        var options = new WheelOutputOptions(MaxSlewPerTick: 0.5, WatchdogMs: 1000);
        var output = new WheelOutput(transport, options, () => clockMs);

        output.SetForce(-1.0);
        output.Dispose();

        Assert.Contains(transport.Writes, w => w[0] == 0xF3 && w[1] == 0x00);
        byte last = transport.Writes[^1][2];
        Assert.Equal(0x80, last);
    }

    [Fact]
    public void Init_emits_native_switch_then_default_range_then_spring_off()
    {
        var transport = new FakeWheelTransport();
        var options = new WheelOutputOptions(MaxSlewPerTick: 0.5, WatchdogMs: 1000);
        var output = new WheelOutput(transport, options, () => 0);

        output.Init();

        Assert.Equal(3, transport.Writes.Count);
        Assert.Equal(Lg4ffReports.NativeSwitch(), transport.Writes[0]);
        Assert.Equal(Lg4ffReports.SetRange(options.DefaultRangeDeg), transport.Writes[1]);
        Assert.Equal(Lg4ffReports.SpringOff(), transport.Writes[2]);
    }
}
