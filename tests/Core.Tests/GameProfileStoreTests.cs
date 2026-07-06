using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class GameProfileStoreTests : IDisposable
{
    private readonly string _tempPath;

    public GameProfileStoreTests()
    {
        _tempPath = Path.Combine(Path.GetTempPath(), $"OpenG27FFB.Tests.{Guid.NewGuid():N}", "game-profiles.json");
    }

    public void Dispose()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_tempPath);
            if (dir is not null && Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch
        {
            // best effort cleanup
        }
    }

    [Fact]
    public void Load_returns_default_wreckfest2_profile_when_file_missing()
    {
        List<GameProfile> profiles = GameProfileStore.Load(_tempPath);

        GameProfile profile = Assert.Single(profiles);
        Assert.Equal("Wreckfest 2", profile.Name);
        Assert.Equal("Wreckfest2", profile.ProcessMatch);
        Assert.Equal(540, profile.RotationDeg);
        Assert.Equal(0, profile.AutocenterStrength);
        Assert.Equal(0, profile.DamperStrength);
    }

    [Fact]
    public void Load_returns_defaults_when_file_is_corrupt()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_tempPath)!);
        File.WriteAllText(_tempPath, "{ not valid json ][");

        List<GameProfile> profiles = GameProfileStore.Load(_tempPath);

        Assert.Single(profiles);
    }

    [Fact]
    public void Save_then_load_round_trips_all_fields()
    {
        var original = new List<GameProfile>
        {
            new("Wreckfest 2", "Wreckfest2", 540, 0, 0),
            new("Assetto Corsa", "acs", 900, 60, 20),
        };

        GameProfileStore.Save(original, _tempPath);
        List<GameProfile> loaded = GameProfileStore.Load(_tempPath);

        Assert.Equal(original, loaded);
    }

    [Fact]
    public void Save_creates_directory_if_missing()
    {
        Assert.False(File.Exists(_tempPath));

        GameProfileStore.Save(new List<GameProfile>(), _tempPath);

        Assert.True(File.Exists(_tempPath));
    }

    [Fact]
    public void Save_empty_list_then_load_returns_empty_list_not_defaults()
    {
        GameProfileStore.Save(new List<GameProfile>(), _tempPath);

        List<GameProfile> loaded = GameProfileStore.Load(_tempPath);

        Assert.Empty(loaded);
    }
}
