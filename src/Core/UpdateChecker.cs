using System.Text.Json;

namespace OpenG27.Core;

/// <summary>
/// Describes an available update parsed from a GitHub release: the release
/// <paramref name="Version"/> (tag, "v" stripped), the <c>.zip</c> asset's
/// <paramref name="DownloadUrl"/> and <paramref name="Size"/> (bytes), and its
/// optional <paramref name="Sha256"/> digest (lowercase hex, no "sha256:"
/// prefix) used to verify the download.
/// </summary>
public record UpdateInfo(string Version, string DownloadUrl, long Size, string? Sha256);

/// <summary>
/// Abstraction over the GitHub "latest release" fetch so the update logic is
/// unit-testable without a network: tests supply the release JSON directly,
/// production uses <see cref="GitHubReleaseFetcher"/>. Implementations must
/// never throw — a null result means "no update / offline".
/// </summary>
public interface IReleaseFetcher
{
    /// <summary>
    /// Returns the GitHub "latest release" JSON text, or null on any
    /// network/HTTP/rate-limit error (never throws).
    /// </summary>
    Task<string?> FetchLatestReleaseJsonAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Pure, network-free update logic: SemVer comparison and GitHub release-JSON
/// parsing. The live fetch is injected via <see cref="IReleaseFetcher"/> so
/// every method here can be unit-tested without touching the network.
/// </summary>
public static class UpdateChecker
{
    /// <summary>
    /// True when <paramref name="latest"/> is a strictly newer version than
    /// <paramref name="current"/>. Both strings may carry a leading "v"
    /// (stripped) and are parsed as dotted numeric SemVer (e.g. "1.0.10").
    /// Unequal segment counts are zero-padded ("1.1" &gt; "1.0.9"). Any
    /// non-numeric segment (garbage) means "no update" — returns false.
    /// </summary>
    public static bool IsNewer(string latest, string current)
    {
        if (!TryParseVersion(latest, out int[] latestParts) ||
            !TryParseVersion(current, out int[] currentParts))
            return false;

        int len = Math.Max(latestParts.Length, currentParts.Length);
        for (int i = 0; i < len; i++)
        {
            int l = i < latestParts.Length ? latestParts[i] : 0;
            int c = i < currentParts.Length ? currentParts[i] : 0;
            if (l != c)
                return l > c;
        }

        return false; // equal
    }

    private static bool TryParseVersion(string? version, out int[] parts)
    {
        parts = Array.Empty<int>();
        if (string.IsNullOrWhiteSpace(version))
            return false;

        string trimmed = version.Trim();
        if (trimmed.Length > 0 && (trimmed[0] == 'v' || trimmed[0] == 'V'))
            trimmed = trimmed[1..];

        string[] segments = trimmed.Split('.');
        var result = new int[segments.Length];
        for (int i = 0; i < segments.Length; i++)
        {
            if (!int.TryParse(segments[i], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int n))
                return false; // non-numeric segment -> treat as no-update
            result[i] = n;
        }

        parts = result;
        return true;
    }

    /// <summary>
    /// Parses a GitHub "latest release" JSON document and returns an
    /// <see cref="UpdateInfo"/> when its <c>tag_name</c> is newer than
    /// <paramref name="currentVersion"/> AND it has a <c>.zip</c> asset;
    /// otherwise null. The asset's <c>digest</c> (e.g. "sha256:&lt;hex&gt;")
    /// is parsed into <see cref="UpdateInfo.Sha256"/> when present. Never
    /// throws — malformed JSON returns null.
    /// </summary>
    public static UpdateInfo? ParseRelease(string releaseJson, string currentVersion)
    {
        if (string.IsNullOrWhiteSpace(releaseJson))
            return null;

        try
        {
            using JsonDocument doc = JsonDocument.Parse(releaseJson);
            JsonElement root = doc.RootElement;

            if (!root.TryGetProperty("tag_name", out JsonElement tagEl))
                return null;
            string? tag = tagEl.GetString();
            if (string.IsNullOrWhiteSpace(tag))
                return null;

            if (!IsNewer(tag, currentVersion))
                return null;

            if (!root.TryGetProperty("assets", out JsonElement assets) ||
                assets.ValueKind != JsonValueKind.Array)
                return null;

            foreach (JsonElement asset in assets.EnumerateArray())
            {
                string? name = asset.TryGetProperty("name", out JsonElement nameEl) ? nameEl.GetString() : null;
                if (name is null || !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    continue;

                string? url = asset.TryGetProperty("browser_download_url", out JsonElement urlEl) ? urlEl.GetString() : null;
                if (string.IsNullOrWhiteSpace(url))
                    continue;

                long size = asset.TryGetProperty("size", out JsonElement sizeEl) && sizeEl.TryGetInt64(out long s) ? s : 0;
                string? sha256 = ExtractSha256(asset);

                return new UpdateInfo(NormalizeVersion(tag), url, size, sha256);
            }

            return null; // no .zip asset
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Fetches the latest release via <paramref name="fetcher"/> and returns an
    /// <see cref="UpdateInfo"/> when a newer version is available, else null.
    /// Never throws — any network/parse error (or offline) yields null,
    /// treated as "no update".
    /// </summary>
    public static async Task<UpdateInfo?> CheckForUpdateAsync(
        IReleaseFetcher fetcher, string currentVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fetcher);
        try
        {
            string? json = await fetcher.FetchLatestReleaseJsonAsync(cancellationToken).ConfigureAwait(false);
            return json is null ? null : ParseRelease(json, currentVersion);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Extracts the lowercase hex SHA-256 from an asset's "digest" ("sha256:&lt;hex&gt;"), or null.</summary>
    private static string? ExtractSha256(JsonElement asset)
    {
        if (!asset.TryGetProperty("digest", out JsonElement digestEl))
            return null;
        string? digest = digestEl.GetString();
        if (string.IsNullOrWhiteSpace(digest))
            return null;

        const string prefix = "sha256:";
        int idx = digest.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
            return null;

        string hex = digest[(idx + prefix.Length)..].Trim();
        return hex.Length == 0 ? null : hex;
    }

    /// <summary>Strips a leading "v"/"V" from a release tag for display/compare.</summary>
    private static string NormalizeVersion(string tag)
    {
        string t = tag.Trim();
        return t.Length > 0 && (t[0] == 'v' || t[0] == 'V') ? t[1..] : t;
    }
}
