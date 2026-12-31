using UtilityLab.Agent;
using UtilityLab.Api.Modules.Maps;
using UtilityLab.Contracts;

namespace UtilityLab.Tests;

public sealed class ContractsTests
{
    private static readonly MapVersion Mirage = new()
    {
        Id = Guid.NewGuid(), MapId = "de_mirage", Label = "CS2", RadarImage = "", RadarSize = 1024, OriginX = -3230, OriginY = 1713, Scale = 5,
    };

    [Fact]
    public void Radar_projection_flips_the_y_axis()
    {
        Assert.Equal(new RadarPoint(0, 0), Mirage.ToRadar(new WorldPoint(-3230, 1713, 0)));
        Assert.Equal(new RadarPoint(1024, 1024), Mirage.ToRadar(new WorldPoint(-3230 + 5120, 1713 - 5120, 99)));
    }

    [Theory]
    [InlineData(179.5f, -179.5f, 1f)]
    [InlineData(-10f, 10f, 20f)]
    public void Angle_difference_handles_the_yaw_seam(float a, float b, float expected) =>
        Assert.Equal(expected, new ViewAngle(0, a).DifferenceTo(new ViewAngle(0, b)), 3);

    [Theory]
    [InlineData(80f, true)]
    [InlineData(80.5f, false)]
    public void Throw_is_accepted_up_to_the_tolerance(float distance, bool accepted)
    {
        var thrown = new ThrowLanded(null, GrenadeType.Smoke, default, default, ThrowTechnique.Standing, new WorldPoint(distance, 0, 0), []);
        var result = ThrowEvaluation.Of(thrown, default, default, ThrowTechnique.JumpThrow, default, 80);
        Assert.Equal(accepted, result.WithinTolerance);
        Assert.False(result.TechniqueMatches);
    }

    [Fact]
    public void Plugin_messages_survive_the_round_trip()
    {
        var thrown = new ThrowLanded(Guid.NewGuid(), GrenadeType.Flash, new(1, 2, 3), new(-20.5f, 170), ThrowTechnique.JumpThrow, new(4, 5, 6), [new(7, 8, 9)]);
        var copy = Assert.IsType<ThrowLanded>(PluginMessage.FromJson(thrown.ToJson()));
        Assert.Equal(thrown with { Path = copy.Path }, copy);
        Assert.Equal(thrown.Path, copy.Path);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"type":"runConsoleCommand","text":"quit"}""")]
    [InlineData("""{"noType":1}""")]
    public void Unknown_messages_are_ignored(string json) => Assert.Null(PluginMessage.FromJson(json));

    [Fact]
    public void Swiftly_is_added_to_gameinfo_exactly_once()
    {
        const string original = "SearchPaths\r\n{\r\n\t\t\tGame_LowViolence\tcsgo_lv // comment\r\n\t\t\tGame\tcsgo\r\n}\r\n";
        var changed = ServerInstallation.AddSearchPath(original);
        Assert.Contains("csgo_lv // comment\r\n\t\t\tGame\tcsgo/addons/swiftlys2\r\n\t\t\tGame\tcsgo\r\n", changed);
        Assert.Equal(changed, ServerInstallation.AddSearchPath(changed));
        Assert.Throws<InvalidOperationException>(() => ServerInstallation.AddSearchPath("something else"));
    }
}
