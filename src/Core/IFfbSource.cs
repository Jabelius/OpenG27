namespace OpenG27FFB.Core;

/// <summary>
/// A pluggable producer of force frames for <see cref="FfbEngine"/> to consume
/// each tick. Concrete sources (e.g. a future vJoy DirectInput bridge) decode
/// game/effect state into a normalized <see cref="ForceFrame"/>.
/// </summary>
/// <remarks>
/// The plan's original signature is <c>void Start(Profile p)</c>, but
/// <c>Profile</c> is not introduced until Task 12. This interface uses a
/// parameterless <see cref="Start"/> for now; a later task will add profile
/// wiring (either an overload or a constructor-injected profile on concrete
/// sources) without changing this contract's shape for <see cref="FfbEngine"/>.
/// </remarks>
public interface IFfbSource
{
    void Start();
    void Stop();
    bool TryGetFrame(out ForceFrame f);
}
