using System.Text.Json.Serialization;

namespace OpenG27FFB.Core;

/// <summary>
/// What drives the G27's rev/shift-LED bar. <see cref="Manual"/> keeps the
/// Settings-tab slider in control (a static test value). The axis sources map
/// a live normalized input value (0..1) onto the LED bar every UI tick, so the
/// LEDs animate off that axis even in games that don't drive the LEDs
/// themselves — e.g. <see cref="Throttle"/> turns the bar into a throttle
/// meter. <see cref="GameTelemetry"/> instead drives the bar from real engine
/// RPM read from Wreckfest 2's UDP telemetry, as a proper shift indicator.
/// Serialized as its name in config JSON for readability.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RpmLedSource
{
    Manual,
    Throttle,
    Brake,
    Clutch,
    Steering,
    GameTelemetry
}
