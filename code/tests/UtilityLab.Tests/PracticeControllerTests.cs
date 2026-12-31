using UtilityLab.Contracts;
using UtilityLab.Plugin;

namespace UtilityLab.Tests;

public sealed class PracticeControllerTests
{
    private sealed class FakeGame : IPracticeGame
    {
        public event Action<ThrowLanded>? ThrowLanded;
        public event Action<int>? PlayerCountChanged;
        public bool PlayerAlive = true;
        public List<string> Chat { get; } = [];
        public int PlayerCount => 1;
        public bool PlacePlayer(WorldPoint position, ViewAngle angles, GrenadeType grenade) => PlayerAlive;
        public void ClearUtility() { }
        public void Say(string text) => Chat.Add(text);
        public void Run(Action action) => action();
        public void Throw(ThrowLanded thrown) => ThrowLanded?.Invoke(thrown);
        public void Join(int count) => PlayerCountChanged?.Invoke(count);
    }

    private readonly FakeGame _game = new();
    private readonly List<PluginMessage> _sent = [];
    private readonly PracticeController _controller;

    private static readonly LoadLineup Lineup =
        new(Guid.NewGuid(), "Cat smoke", default, default, GrenadeType.Smoke, ThrowTechnique.JumpThrow, new WorldPoint(100, 0, 0), 80);

    private static ThrowLanded Throw(float x, GrenadeType grenade = GrenadeType.Smoke) =>
        new(null, grenade, default, default, ThrowTechnique.Standing, new WorldPoint(x, 0, 0), []);

    public PracticeControllerTests() => _controller = new PracticeController(_game, _sent.Add);

    [Fact]
    public void Throw_is_reported_for_the_loaded_lineup()
    {
        _controller.Handle(Lineup);
        _game.Throw(Throw(90));
        Assert.Equal(Lineup.LineupId, Assert.IsType<ThrowLanded>(Assert.Single(_sent)).LineupId);
        Assert.StartsWith("Good! 10 units", _game.Chat[^1]);
    }

    [Fact]
    public void Miss_names_the_expected_technique()
    {
        _controller.Handle(Lineup);
        _game.Throw(Throw(500));
        Assert.Contains("Missed by 400", _game.Chat[^1]);
        Assert.Contains("jump throw", _game.Chat[^1]);
    }

    [Fact]
    public void Another_grenade_type_is_not_judged()
    {
        _controller.Handle(Lineup);
        var messages = _game.Chat.Count;
        _game.Throw(Throw(500, GrenadeType.Flash));
        Assert.Equal(messages, _game.Chat.Count);
    }

    [Fact]
    public void Loading_without_a_living_player_fails()
    {
        _game.PlayerAlive = false;
        _controller.Handle(Lineup);
        Assert.IsType<CommandFailed>(Assert.Single(_sent));
    }
}
