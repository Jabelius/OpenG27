using System.Text.Json.Serialization;

namespace OpenG27FFB.Core;

/// <summary>
/// Physical pedal report byte a game-role pedal can be wired to, named after
/// the raw report index (see <see cref="G27ReportParser"/>) rather than a
/// role — which physical byte carries which pedal's signal can vary by
/// harness/hardware revision, and <see cref="PedalRoleMapping"/> is what maps
/// a role (Throttle/Brake/Clutch) onto one of these. Serialized as its name
/// (e.g. "Idx8") in config JSON for readability.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PedalChannel
{
    Idx6 = 6,
    Idx7 = 7,
    Idx8 = 8
}

/// <summary>
/// Maps each game-role pedal (Throttle/Brake/Clutch) to the physical report
/// byte (<see cref="PedalChannel"/>) it reads from. This exists so a user
/// whose G27 wiring/harness disagrees with the hardware-confirmed default
/// (e.g. throttle and clutch come out swapped on their particular unit) can
/// correct the assignment themselves from the Settings tab, without any code
/// change. Defaults match the hardware-confirmed mapping validated live via
/// the Monitor tab: Throttle=idx8, Brake=idx7, Clutch=idx6 — the same default
/// <see cref="G27RawState.Throttle"/>/<see cref="G27RawState.Brake"/>/
/// <see cref="G27RawState.Clutch"/> encode as fixed accessors for consumers
/// (such as the HidMaestro bridge) that intentionally don't go through this
/// remap.
/// </summary>
public sealed class PedalRoleMapping
{
    public PedalChannel Throttle { get; set; } = PedalChannel.Idx8;
    public PedalChannel Brake { get; set; } = PedalChannel.Idx7;
    public PedalChannel Clutch { get; set; } = PedalChannel.Idx6;
}

/// <summary>Reads a <see cref="G27RawState"/>'s raw pedal byte for a given physical channel.</summary>
public static class G27RawStatePedalChannelExtensions
{
    /// <summary>
    /// Returns the raw pedal byte for <paramref name="channel"/> — idx6/idx7/idx8
    /// map positionally to <see cref="G27RawState.Pedal0"/>/<see cref="G27RawState.Pedal1"/>/
    /// <see cref="G27RawState.Pedal2"/> regardless of which game role (if any)
    /// is currently assigned to that channel via <see cref="PedalRoleMapping"/>.
    /// </summary>
    public static byte GetChannelRaw(this G27RawState state, PedalChannel channel) => channel switch
    {
        PedalChannel.Idx6 => state.Pedal0,
        PedalChannel.Idx7 => state.Pedal1,
        PedalChannel.Idx8 => state.Pedal2,
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, "Unknown pedal channel.")
    };
}
