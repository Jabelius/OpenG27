using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class G27ReportParserTests
{
    [Fact]
    public void Parses_baseline_report_center_steering_rest_pedals()
    {
        // 00 08 00 00 00 80 FF FF FF 67 78 98
        byte[] report = { 0x00, 0x08, 0x00, 0x00, 0x00, 0x80, 0xFF, 0xFF, 0xFF, 0x67, 0x78, 0x98 };

        G27RawState state = G27ReportParser.Parse(report);

        Assert.Equal(0x8000, state.Steering);
        Assert.Equal(0xFF, state.Pedal0);
        Assert.Equal(0xFF, state.Pedal1);
        Assert.Equal(0xFF, state.Pedal2);
    }

    [Fact]
    public void Steering_is_little_endian_low_then_high()
    {
        byte[] report = { 0, 0, 0, 0, 0x34, 0x12, 0xFF, 0xFF, 0xFF, 0, 0, 0 };

        G27RawState state = G27ReportParser.Parse(report);

        Assert.Equal(0x1234, state.Steering);
    }

    [Fact]
    public void Pedals_map_to_idx6_idx7_idx8_in_throttle_brake_clutch_order()
    {
        byte[] report = { 0, 0, 0, 0, 0, 0x80, 0x11, 0x22, 0x33, 0, 0, 0 };

        G27RawState state = G27ReportParser.Parse(report);

        Assert.Equal(0x11, state.Pedal0);
        Assert.Equal(0x22, state.Pedal1);
        Assert.Equal(0x33, state.Pedal2);
    }

    [Fact]
    public void Throws_ArgumentNullException_for_null_report()
    {
        Assert.Throws<ArgumentNullException>(() => G27ReportParser.Parse(null!));
    }

    [Fact]
    public void Throws_ArgumentException_for_short_report()
    {
        byte[] tooShort = { 0, 0, 0, 0, 0, 0, 0, 0 }; // 8 bytes, need 9 (idx0..idx8)

        Assert.Throws<ArgumentException>(() => G27ReportParser.Parse(tooShort));
    }
}
