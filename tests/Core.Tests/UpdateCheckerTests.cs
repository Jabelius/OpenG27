using OpenG27.Core;
using Xunit;

namespace Core.Tests;

public class UpdateCheckerTests
{
    // ---- IsNewer version comparison ------------------------------------

    [Theory]
    [InlineData("1.0.2", "1.0.1", true)]   // newer patch
    [InlineData("1.1.0", "1.0.9", true)]   // newer minor beats bigger patch
    [InlineData("2.0.0", "1.9.9", true)]   // newer major
    [InlineData("1.0.0", "1.0.1", false)]  // older
    [InlineData("1.0.1", "1.0.1", false)]  // equal
    [InlineData("v1.0.2", "1.0.1", true)]  // leading "v" on latest
    [InlineData("1.0.2", "v1.0.1", true)]  // leading "v" on current
    [InlineData("V1.0.2", "1.0.1", true)]  // capital V
    [InlineData("1.0.10", "1.0.9", true)]  // numeric, not lexical
    [InlineData("1.0.9", "1.0.10", false)]
    [InlineData("1.1", "1.0.9", true)]     // unequal segment counts
    [InlineData("1.0", "1.0.0", false)]    // padded-equal
    public void IsNewer_compares_dotted_semver(string latest, string current, bool expected)
    {
        Assert.Equal(expected, UpdateChecker.IsNewer(latest, current));
    }

    [Theory]
    [InlineData("garbage", "1.0.1")]
    [InlineData("1.0.x", "1.0.1")]
    [InlineData("1.0.1", "not-a-version")]
    [InlineData("", "1.0.1")]
    [InlineData("1.0.-1", "1.0.1")] // negative sign is non-numeric under NumberStyles.None
    public void IsNewer_treats_garbage_as_no_update(string latest, string current)
    {
        Assert.False(UpdateChecker.IsNewer(latest, current));
    }

    // ---- ParseRelease --------------------------------------------------

    private const string ReleaseWithDigest = """
    {
      "tag_name": "v1.0.2",
      "assets": [
        {
          "name": "OpenG27-v1.0.2-win-x64.zip",
          "browser_download_url": "https://example.com/OpenG27-v1.0.2-win-x64.zip",
          "size": 12345678,
          "digest": "sha256:ABCDEF0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789"
        }
      ]
    }
    """;

    private const string ReleaseWithoutDigest = """
    {
      "tag_name": "1.0.2",
      "assets": [
        {
          "name": "notes.txt",
          "browser_download_url": "https://example.com/notes.txt",
          "size": 10
        },
        {
          "name": "OpenG27-1.0.2-win-x64.zip",
          "browser_download_url": "https://example.com/OpenG27-1.0.2-win-x64.zip",
          "size": 999
        }
      ]
    }
    """;

    [Fact]
    public void ParseRelease_extracts_zip_asset_and_sha256_digest()
    {
        UpdateInfo? info = UpdateChecker.ParseRelease(ReleaseWithDigest, "1.0.1");

        Assert.NotNull(info);
        Assert.Equal("1.0.2", info!.Version); // "v" stripped
        Assert.Equal("https://example.com/OpenG27-v1.0.2-win-x64.zip", info.DownloadUrl);
        Assert.Equal(12345678, info.Size);
        Assert.Equal("ABCDEF0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789", info.Sha256);
    }

    [Fact]
    public void ParseRelease_finds_zip_among_other_assets_without_digest()
    {
        UpdateInfo? info = UpdateChecker.ParseRelease(ReleaseWithoutDigest, "1.0.1");

        Assert.NotNull(info);
        Assert.Equal("1.0.2", info!.Version);
        Assert.EndsWith(".zip", info.DownloadUrl);
        Assert.Equal(999, info.Size);
        Assert.Null(info.Sha256);
    }

    [Fact]
    public void ParseRelease_returns_null_when_not_newer()
    {
        Assert.Null(UpdateChecker.ParseRelease(ReleaseWithDigest, "1.0.2"));
        Assert.Null(UpdateChecker.ParseRelease(ReleaseWithDigest, "2.0.0"));
    }

    [Fact]
    public void ParseRelease_returns_null_when_no_zip_asset()
    {
        const string json = """
        { "tag_name": "v9.9.9", "assets": [ { "name": "setup.exe", "browser_download_url": "https://x/setup.exe", "size": 1 } ] }
        """;
        Assert.Null(UpdateChecker.ParseRelease(json, "1.0.1"));
    }

    [Fact]
    public void ParseRelease_returns_null_on_malformed_json()
    {
        Assert.Null(UpdateChecker.ParseRelease("{ not json", "1.0.1"));
        Assert.Null(UpdateChecker.ParseRelease("", "1.0.1"));
    }

    // ---- CheckForUpdateAsync (injected fetcher, no network) ------------

    private sealed class StubFetcher : IReleaseFetcher
    {
        private readonly string? _json;
        public StubFetcher(string? json) => _json = json;
        public Task<string?> FetchLatestReleaseJsonAsync(CancellationToken cancellationToken = default) => Task.FromResult(_json);
    }

    [Fact]
    public async Task CheckForUpdateAsync_returns_update_when_newer()
    {
        UpdateInfo? info = await UpdateChecker.CheckForUpdateAsync(new StubFetcher(ReleaseWithDigest), "1.0.1");
        Assert.NotNull(info);
        Assert.Equal("1.0.2", info!.Version);
    }

    [Fact]
    public async Task CheckForUpdateAsync_returns_null_when_offline()
    {
        UpdateInfo? info = await UpdateChecker.CheckForUpdateAsync(new StubFetcher(null), "1.0.1");
        Assert.Null(info);
    }

    [Fact]
    public async Task CheckForUpdateAsync_returns_null_when_up_to_date()
    {
        UpdateInfo? info = await UpdateChecker.CheckForUpdateAsync(new StubFetcher(ReleaseWithDigest), "1.0.2");
        Assert.Null(info);
    }
}
