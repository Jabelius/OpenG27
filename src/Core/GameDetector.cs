namespace OpenG27FFB.Core;

/// <summary>
/// Polls the running process list on a timer (~2s by default) and raises
/// <see cref="GameActivated"/>/<see cref="GameDeactivated"/> only on
/// transitions (not on every poll), by matching against a set of
/// <see cref="GameProfile"/>s via <see cref="GameProfile.MatchProcess"/>.
///
/// The process-name source is injectable (<paramref name="processNameProvider"/>
/// on the constructor) so the transition logic is unit-testable without
/// touching real OS processes; it defaults to
/// <c>Process.GetProcesses().Select(p =&gt; p.ProcessName)</c>.
///
/// <see cref="Poll"/> is public so tests (and callers who want a
/// deterministic, timer-free check) can drive a detection cycle directly.
/// </summary>
public sealed class GameDetector : IDisposable
{
    private readonly object _lock = new();
    private readonly Func<IEnumerable<string>> _processNameProvider;
    private readonly System.Timers.Timer _timer;
    private IReadOnlyList<GameProfile> _profiles;
    private GameProfile? _active;

    /// <summary>Raised when a configured game transitions from not-running to running.</summary>
    public event EventHandler<GameProfile>? GameActivated;

    /// <summary>Raised when the previously-active game's process is no longer found running.</summary>
    public event EventHandler<GameProfile>? GameDeactivated;

    public GameDetector(
        IReadOnlyList<GameProfile> profiles,
        Func<IEnumerable<string>>? processNameProvider = null,
        TimeSpan? pollInterval = null)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        _profiles = profiles;
        _processNameProvider = processNameProvider ?? DefaultProcessNameProvider;

        _timer = new System.Timers.Timer((pollInterval ?? TimeSpan.FromSeconds(2)).TotalMilliseconds) { AutoReset = true };
        _timer.Elapsed += (_, _) => Poll();
    }

    /// <summary>The currently-matched profile, or null if no configured game is running.</summary>
    public GameProfile? ActiveProfile
    {
        get { lock (_lock) return _active; }
    }

    /// <summary>Swaps in a new profile list (e.g. after the user edits profiles) without restarting the timer.</summary>
    public void UpdateProfiles(IReadOnlyList<GameProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        lock (_lock) _profiles = profiles;
    }

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();

    /// <summary>
    /// Runs one detection cycle: reads the process-name provider, matches it
    /// against the current profiles, and fires <see cref="GameActivated"/>/
    /// <see cref="GameDeactivated"/> only if the matched profile differs from
    /// the previously-active one. Safe to call directly (e.g. from tests) —
    /// does not require the timer to be running.
    /// </summary>
    public void Poll()
    {
        IReadOnlyList<GameProfile> profiles;
        GameProfile? previous;
        lock (_lock)
        {
            profiles = _profiles;
            previous = _active;
        }

        GameProfile? matched = GameProfile.MatchProcess(_processNameProvider(), profiles);

        if (matched == previous)
            return;

        lock (_lock) _active = matched;

        if (previous is not null)
            GameDeactivated?.Invoke(this, previous);
        if (matched is not null)
            GameActivated?.Invoke(this, matched);
    }

    public void Dispose() => _timer.Dispose();

    private static IEnumerable<string> DefaultProcessNameProvider() =>
        System.Diagnostics.Process.GetProcesses().Select(p => p.ProcessName);
}
