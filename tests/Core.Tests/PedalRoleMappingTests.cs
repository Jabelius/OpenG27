using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class PedalRoleMappingTests
{
    [Fact]
    public void Default_mapping_matches_hardware_confirmed_channels()
    {
        var mapping = new PedalRoleMapping();

        Assert.Equal(PedalChannel.Idx8, mapping.Throttle);
        Assert.Equal(PedalChannel.Idx7, mapping.Brake);
        Assert.Equal(PedalChannel.Idx6, mapping.Clutch);
    }

    [Fact]
    public void GetChannelRaw_reads_the_positional_pedal_byte_for_each_channel()
    {
        var state = new G27RawState(Steering: 0x8000, Pedal0: 0x11, Pedal1: 0x22, Pedal2: 0x33);

        Assert.Equal(0x11, state.GetChannelRaw(PedalChannel.Idx6));
        Assert.Equal(0x22, state.GetChannelRaw(PedalChannel.Idx7));
        Assert.Equal(0x33, state.GetChannelRaw(PedalChannel.Idx8));
    }

    [Fact]
    public void GetChannelRaw_with_default_mapping_matches_the_fixed_semantic_accessors()
    {
        // The default PedalRoleMapping must reproduce exactly what
        // G27RawState.Throttle/Brake/Clutch already return, so switching the
        // Monitor/Calibration code paths over to the remap is a no-op for
        // anyone who hasn't touched the Settings-tab pedal assignment.
        var state = new G27RawState(Steering: 0x8000, Pedal0: 0xAA, Pedal1: 0xBB, Pedal2: 0xCC);
        var mapping = new PedalRoleMapping();

        Assert.Equal(state.Throttle, state.GetChannelRaw(mapping.Throttle));
        Assert.Equal(state.Brake, state.GetChannelRaw(mapping.Brake));
        Assert.Equal(state.Clutch, state.GetChannelRaw(mapping.Clutch));
    }

    [Fact]
    public void GetChannelRaw_throws_for_an_out_of_range_channel()
    {
        var state = new G27RawState(Steering: 0, Pedal0: 0, Pedal1: 0, Pedal2: 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => state.GetChannelRaw((PedalChannel)99));
    }
}
