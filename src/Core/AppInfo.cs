namespace OpenG27.Core;

/// <summary>
/// Single source of truth for the application version. The About tab reads
/// <see cref="Version"/> (rather than a hardcoded string) and the updater
/// compares GitHub release tags against it. Bump this — and cut a matching
/// <c>vX.Y.Z</c> GitHub release tag — for every release.
/// </summary>
public static class AppInfo
{
    /// <summary>Current app version (SemVer, no leading "v").</summary>
    public const string Version = "1.0.5";
}
