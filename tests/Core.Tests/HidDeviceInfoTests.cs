using OpenG27.Core;
using Xunit;

namespace Core.Tests;

public class HidDeviceInfoTests
{
    [Fact]
    public void ToDisplayString_formats_name_and_uppercase_hex_ids()
        => Assert.Equal(
            "G27 Racing Wheel  —  VID_046D/PID_C294",
            new HidDeviceInfo("G27 Racing Wheel", 0x046D, 0xC294, @"\\?\hid#vid_046d").ToDisplayString());

    [Fact]
    public void ToDisplayString_pads_short_ids_to_four_hex_digits()
        => Assert.Equal(
            "Thing  —  VID_0001/PID_000F",
            new HidDeviceInfo("Thing", 0x1, 0xF, "p").ToDisplayString());

    [Theory]
    [InlineData(0x046D, 0xC29B, true)]  // native G27
    [InlineData(0x046D, 0xC294, true)]  // compat (Driving Force GT) G27
    [InlineData(0x046D, 0xC262, false)] // some other Logitech device
    [InlineData(0x1234, 0xC29B, false)] // right PID, wrong VID
    public void IsG27_matches_only_logitech_g27_pids(int vid, int pid, bool expected)
        => Assert.Equal(expected, new HidDeviceInfo("d", vid, pid, "p").IsG27);

    [Theory]
    [InlineData(0x046D, true)]
    [InlineData(0x1234, false)]
    public void IsLogitech_matches_only_vid_046d(int vid, bool expected)
        => Assert.Equal(expected, new HidDeviceInfo("d", vid, 0x0000, "p").IsLogitech);
}
