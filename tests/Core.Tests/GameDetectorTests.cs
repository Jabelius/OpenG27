using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class GameDetectorTests
{
    private static readonly GameProfile Wreckfest2 = new("Wreckfest 2", "Wreckfest2", 540, 0, 0);
    private static readonly GameProfile AssettoCorsa = new("Assetto Corsa", "acs", 900, 60, 20);

    [Fact]
    public void Poll_does_not_fire_when_no_matching_process_is_running()
    {
        IEnumerable<string> running = new[] { "explorer" };
        var detector = new GameDetector(new[] { Wreckfest2 }, () => running, TimeSpan.FromDays(1));

        bool activated = false, deactivated = false;
        detector.GameActivated += (_, _) => activated = true;
        detector.GameDeactivated += (_, _) => deactivated = true;

        detector.Poll();

        Assert.False(activated);
        Assert.False(deactivated);
        Assert.Null(detector.ActiveProfile);
    }

    [Fact]
    public void Poll_fires_GameActivated_once_when_matching_process_appears()
    {
        IEnumerable<string> running = new[] { "Wreckfest2" };
        var detector = new GameDetector(new[] { Wreckfest2 }, () => running, TimeSpan.FromDays(1));

        var activations = new List<GameProfile>();
        detector.GameActivated += (_, p) => activations.Add(p);

        detector.Poll();

        GameProfile activation = Assert.Single(activations);
        Assert.Equal(Wreckfest2, activation);
        Assert.Equal(Wreckfest2, detector.ActiveProfile);
    }

    [Fact]
    public void Poll_does_not_refire_GameActivated_while_process_stays_running()
    {
        IEnumerable<string> running = new[] { "Wreckfest2" };
        var detector = new GameDetector(new[] { Wreckfest2 }, () => running, TimeSpan.FromDays(1));

        int activationCount = 0;
        detector.GameActivated += (_, _) => activationCount++;

        detector.Poll();
        detector.Poll();
        detector.Poll();

        Assert.Equal(1, activationCount);
    }

    [Fact]
    public void Poll_fires_GameDeactivated_when_process_disappears()
    {
        var running = new List<string> { "Wreckfest2" };
        var detector = new GameDetector(new[] { Wreckfest2 }, () => running, TimeSpan.FromDays(1));

        var deactivations = new List<GameProfile>();
        detector.GameDeactivated += (_, p) => deactivations.Add(p);

        detector.Poll(); // activates

        running.Clear();
        detector.Poll(); // deactivates

        GameProfile deactivation = Assert.Single(deactivations);
        Assert.Equal(Wreckfest2, deactivation);
        Assert.Null(detector.ActiveProfile);
    }

    [Fact]
    public void Poll_switching_directly_between_two_games_fires_deactivate_then_activate()
    {
        var running = new List<string> { "Wreckfest2" };
        var detector = new GameDetector(new[] { Wreckfest2, AssettoCorsa }, () => running, TimeSpan.FromDays(1));

        var events = new List<string>();
        detector.GameActivated += (_, p) => events.Add($"activated:{p.Name}");
        detector.GameDeactivated += (_, p) => events.Add($"deactivated:{p.Name}");

        detector.Poll(); // activates Wreckfest2

        running.Clear();
        running.Add("acs");
        detector.Poll(); // deactivates Wreckfest2, activates Assetto Corsa

        Assert.Equal(new[] { "activated:Wreckfest 2", "deactivated:Wreckfest 2", "activated:Assetto Corsa" }, events);
        Assert.Equal(AssettoCorsa, detector.ActiveProfile);
    }

    [Fact]
    public void UpdateProfiles_takes_effect_on_next_poll()
    {
        IEnumerable<string> running = new[] { "acs" };
        var detector = new GameDetector(new[] { Wreckfest2 }, () => running, TimeSpan.FromDays(1));

        detector.Poll();
        Assert.Null(detector.ActiveProfile);

        detector.UpdateProfiles(new[] { Wreckfest2, AssettoCorsa });
        detector.Poll();

        Assert.Equal(AssettoCorsa, detector.ActiveProfile);
    }

    [Fact]
    public void Empty_running_process_list_does_not_throw_and_does_not_match()
    {
        var detector = new GameDetector(new[] { Wreckfest2 }, () => Array.Empty<string>(), TimeSpan.FromDays(1));

        var ex = Record.Exception(() => detector.Poll());

        Assert.Null(ex);
        Assert.Null(detector.ActiveProfile);
    }
}
