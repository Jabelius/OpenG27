using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class Lg4ffReportsTests
{
    [Fact]
    public void ConstantForce_centered_matches_protocol_table()
        => Assert.Equal(new byte[] { 0x11, 0x08, 0x80, 0x80, 0x00, 0x00, 0x00 }, Lg4ffReports.ConstantForce(0x80));

    [Fact]
    public void ConstantForce_full_left()
        => Assert.Equal(new byte[] { 0x11, 0x08, 0x00, 0x80, 0x00, 0x00, 0x00 }, Lg4ffReports.ConstantForce(0x00));

    [Fact]
    public void ConstantForce_full_right()
        => Assert.Equal(new byte[] { 0x11, 0x08, 0xFF, 0x80, 0x00, 0x00, 0x00 }, Lg4ffReports.ConstantForce(0xFF));

    [Fact]
    public void Stop_matches_protocol_table()
        => Assert.Equal(new byte[] { 0xF3, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, Lg4ffReports.Stop());

    [Fact]
    public void SetRange_900_degrees_matches_protocol_table()
        => Assert.Equal(new byte[] { 0xF8, 0x81, 0x84, 0x03, 0x00, 0x00, 0x00 }, Lg4ffReports.SetRange(900));

    [Fact]
    public void SetRange_200_degrees()
        => Assert.Equal(new byte[] { 0xF8, 0x81, 0xC8, 0x00, 0x00, 0x00, 0x00 }, Lg4ffReports.SetRange(200));

    [Fact]
    public void NativeSwitch_matches_protocol_table()
        => Assert.Equal(new byte[] { 0xF8, 0x09, 0x04, 0x01, 0x00, 0x00, 0x00 }, Lg4ffReports.NativeSwitch());

    [Fact]
    public void SpringSet_matches_protocol_table()
        => Assert.Equal(new byte[] { 0xFE, 0x0D, 0x07, 0x07, 0x80, 0x00, 0x00 }, Lg4ffReports.SpringSet(0x07, 0x80));

    [Fact]
    public void SpringEnable_matches_protocol_table()
        => Assert.Equal(new byte[] { 0x14, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, Lg4ffReports.SpringEnable());

    [Fact]
    public void SpringOff_matches_protocol_table_disable_autocenter()
        => Assert.Equal(new byte[] { 0xF5, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, Lg4ffReports.SpringOff());

    [Fact]
    public void Damper_matches_protocol_table()
        => Assert.Equal(new byte[] { 0x21, 0x0C, 0x07, 0x00, 0x07, 0x00, 0x80 }, Lg4ffReports.Damper(0x07, 0x80));

    [Fact]
    public void Damper_zero_coeff()
        => Assert.Equal(new byte[] { 0x21, 0x0C, 0x00, 0x00, 0x00, 0x00, 0xFF }, Lg4ffReports.Damper(0x00, 0xFF));

    [Fact]
    public void Damper_clamps_coeff_above_15_to_15()
        => Assert.Equal(new byte[] { 0x21, 0x0C, 0x0F, 0x00, 0x0F, 0x00, 0x80 }, Lg4ffReports.Damper(0xFF, 0x80));

    [Fact]
    public void DamperOff_matches_protocol_table_stop_slot_1()
        => Assert.Equal(new byte[] { 0x23, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, Lg4ffReports.DamperOff());

    [Fact]
    public void Friction_matches_protocol_table()
        => Assert.Equal(new byte[] { 0x21, 0x0E, 0x40, 0x40, 0xFF, 0x00, 0x00 }, Lg4ffReports.Friction(0x40, 0xFF));

    [Fact]
    public void Friction_zero_coeff()
        => Assert.Equal(new byte[] { 0x21, 0x0E, 0x00, 0x00, 0x80, 0x00, 0x00 }, Lg4ffReports.Friction(0x00, 0x80));

    [Fact]
    public void Friction_full_byte_coeff_is_not_clamped_unlike_damper()
        => Assert.Equal(new byte[] { 0x21, 0x0E, 0xFF, 0xFF, 0xFF, 0x00, 0x00 }, Lg4ffReports.Friction(0xFF, 0xFF));

    [Fact]
    public void FrictionOff_matches_protocol_table_stop_slot_1()
        => Assert.Equal(new byte[] { 0x23, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, Lg4ffReports.FrictionOff());

    [Fact]
    public void SetLeds_matches_protocol_table()
        => Assert.Equal(new byte[] { 0xF8, 0x12, 0x1F, 0x00, 0x00, 0x00, 0x00 }, Lg4ffReports.SetLeds(0x1F));

    [Fact]
    public void SetLeds_zero_all_off()
        => Assert.Equal(new byte[] { 0xF8, 0x12, 0x00, 0x00, 0x00, 0x00, 0x00 }, Lg4ffReports.SetLeds(0x00));

    [Fact]
    public void LedsOff_matches_SetLeds_zero()
        => Assert.Equal(Lg4ffReports.SetLeds(0x00), Lg4ffReports.LedsOff());

    [Theory]
    [InlineData(0, 0b00000)]
    [InlineData(7, 0b00000)]
    [InlineData(8, 0b00001)]
    [InlineData(24, 0b00001)]
    [InlineData(25, 0b00011)]
    [InlineData(49, 0b00011)]
    [InlineData(50, 0b00111)]
    [InlineData(74, 0b00111)]
    [InlineData(75, 0b01111)]
    [InlineData(89, 0b01111)]
    [InlineData(90, 0b11111)]
    [InlineData(100, 0b11111)]
    public void LedBarForPercent_matches_lg4ff_cumulative_bar_thresholds(int percent, byte expected)
        => Assert.Equal(expected, Lg4ffReports.LedBarForPercent(percent));
}
