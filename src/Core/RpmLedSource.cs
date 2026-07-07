using System.Text.Json.Serialization;

namespace OpenG27FFB.Core;

/// <summary>
/// What drives the G27's rev/shift-LED bar as the GLOBAL (non-telemetry)
/// behavior. <see cref="Manual"/> keeps the Settings-tab slider in control (a
/// static test value). The axis sources map a live normalized input value
/// (0..1) onto the LED bar every UI tick, so the LEDs animate off that axis
/// even in games that don't drive the LEDs themselves — e.g. <see cref="Throttle"/>
/// turns the bar into a throttle meter. Serialized as its name in config JSON
/// for readability.
///
/// Driving the LEDs from real engine RPM is now a per-game-profile setting
/// (<see cref="GameProfile.LedsFromTelemetryRpm"/>), which overrides this global
/// source only while its game is the active/detected one; when the game closes
/// the LEDs revert to whichever source is selected here.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RpmLedSource
{
    Manual,
    Throttle,
    Brake,
    Clutch,
    Steering
}
