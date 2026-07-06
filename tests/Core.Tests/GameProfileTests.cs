using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class GameProfileTests
{
    private static readonly GameProfile Wreckfest2 = new("Wreckfest 2", "Wreckfest2", 540, 0, 0);
    private static readonly GameProfile AssettoCorsa = new("Assetto Corsa", "acs", 900, 60, 20);

    [Fact]
    public void MatchProcess_returns_profile_when_running_name_contains_process_match()
    {
        GameProfile? matched = GameProfile.MatchProcess(new[] { "Wreckfest2" }, new[] { Wreckfest2 });

        Assert.Equal(Wreckfest2, matched);
    }

    [Fact]
    public void MatchProcess_returns_null_when_no_running_name_matches()
    {
        GameProfile? matched = GameProfile.MatchProcess(new[] { "explorer", "chrome" }, new[] { Wreckfest2 });

        Assert.Null(matched);
    }

    [Fact]
    public void MatchProcess_is_case_insensitive()
    {
        GameProfile? matched = GameProfile.MatchProcess(new[] { "WRECKFEST2" }, new[] { Wreckfest2 });

        Assert.Equal(Wreckfest2, matched);
    }

    [Fact]
    public void MatchProcess_returns_null_for_empty_running_process_list()
    {
        GameProfile? matched = GameProfile.MatchProcess(Array.Empty<string>(), new[] { Wreckfest2 });

        Assert.Null(matched);
    }

    [Fact]
    public void MatchProcess_returns_null_for_empty_profile_list()
    {
        GameProfile? matched = GameProfile.MatchProcess(new[] { "Wreckfest2" }, Array.Empty<GameProfile>());

        Assert.Null(matched);
    }

    [Fact]
    public void MatchProcess_matches_as_substring_not_exact_equality()
    {
        // Real process names for a running game are often e.g. "Wreckfest2_x64" or similar.
        GameProfile? matched = GameProfile.MatchProcess(new[] { "Wreckfest2_x64" }, new[] { Wreckfest2 });

        Assert.Equal(Wreckfest2, matched);
    }

    [Fact]
    public void MatchProcess_returns_first_matching_profile_in_list_order()
    {
        var profiles = new[] { Wreckfest2, AssettoCorsa };

        GameProfile? matched = GameProfile.MatchProcess(new[] { "acs", "Wreckfest2" }, profiles);

        Assert.Equal(Wreckfest2, matched);
    }

    [Fact]
    public void MatchProcess_ignores_profiles_with_empty_process_match()
    {
        var blank = new GameProfile("Blank", "", 900, 0, 0);

        GameProfile? matched = GameProfile.MatchProcess(new[] { "anything" }, new[] { blank });

        Assert.Null(matched);
    }
}
