namespace OpenG27.Core;

/// <summary>
/// Live <see cref="IReleaseFetcher"/> that GETs the GitHub "latest release"
/// endpoint for <c>Jabelius/OpenG27</c> with the required <c>User-Agent</c> and
/// <c>Accept</c> headers. Never throws — any network/HTTP/rate-limit failure
/// returns null (treated as "no update / offline").
/// </summary>
public sealed class GitHubReleaseFetcher : IReleaseFetcher
{
    /// <summary>Default GitHub API endpoint for the repo's latest release.</summary>
    public const string LatestReleaseUrl = "https://api.github.com/repos/Jabelius/OpenG27/releases/latest";

    private static readonly HttpClient Http = CreateClient();
    private readonly string _url;

    public GitHubReleaseFetcher(string? url = null) => _url = url ?? LatestReleaseUrl;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OpenG27-Updater");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public async Task<string?> FetchLatestReleaseJsonAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await Http.GetAsync(_url, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;
            return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            return null; // offline / DNS / timeout / rate-limit — treat as no update
        }
    }
}
