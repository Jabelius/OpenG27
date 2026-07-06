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
    public void Pedal_raw_fields_map_to_idx6_idx7_idx8_positionally()
    {
        byte[] report = { 0, 0, 0, 0, 0, 0x80, 0x11, 0x22, 0x33, 0, 0, 0 };

        G27RawState state = G27ReportParser.Parse(report);

        Assert.Equal(0x11, state.Pedal0);
        Assert.Equal(0x22, state.Pedal1);
        Assert.Equal(0x33, state.Pedal2);
    }

    [Fact]
    public void Semantic_pedal_properties_use_hardware_confirmed_order_idx6_clutch_idx7_brake_idx8_throttle()
    {
        // Hardware-confirmed via the live monitor: idx6=Clutch, idx7=Brake, idx8=Throttle.
        var state = new G27RawState(Steering: 0x8000, Pedal0: 0xAA, Pedal1: 0xBB, Pedal2: 0xCC);

        Assert.Equal(0xAA, state.Clutch);
        Assert.Equal(0xBB, state.Brake);
        Assert.Equal(0xCC, state.Throttle);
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

    [Fact]
    public void Buttons_defaults_to_zero_when_report_has_no_bytes_past_idx8()
    {
        byte[] report = { 0, 0, 0, 0, 0, 0x80, 0xFF, 0xFF, 0xFF }; // exactly MinLength, nothing past idx8

        G27RawState state = G27ReportParser.Parse(report);

        Assert.Equal(0UL, state.Buttons);
    }

    [Fact]
    public void Buttons_packs_bytes_from_idx9_onward_little_endian()
    {
        byte[] report = { 0, 0, 0, 0, 0, 0x80, 0xFF, 0xFF, 0xFF, 0x01, 0x02, 0x03 };

        G27RawState state = G27ReportParser.Parse(report);

        Assert.Equal(0x030201UL, state.Buttons);
    }

    [Fact]
    public void ExtractButtonBits_returns_zero_when_start_index_is_past_the_end()
    {
        byte[] report = { 1, 2, 3 };

        Assert.Equal(0UL, G27ReportParser.ExtractButtonBits(report, 9));
    }

    [Fact]
    public void ExtractButtonBits_throws_on_null_report()
    {
        Assert.Throws<ArgumentNullException>(() => G27ReportParser.ExtractButtonBits(null!, 0));
    }
}
