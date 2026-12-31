using UtilityLab.Contracts;

// Stands in for the game: every loaded lineup is "thrown" two seconds later, sometimes badly.
var map = Environment.GetEnvironmentVariable(PluginEnvironment.Map) ?? "de_mirage";
var stopped = new TaskCompletionSource();
AgentLink? link = null;
link = AgentLink.FromEnvironment(OnMessage, () =>
{
    link!.Send(new PluginReady(map, "simulator"));
    link.Send(new PlayersChanged(1));
});
if (link is null)
{
    Console.Error.WriteLine("The simulator has to be started by the agent.");
    return 1;
}

Console.CancelKeyPress += (_, _) => stopped.TrySetResult();
link.Start();
await stopped.Task;
return 0;

void OnMessage(PluginMessage message)
{
    if (message is LoadLineup lineup) _ = ThrowAsync(lineup);
}

async Task ThrowAsync(LoadLineup lineup)
{
    await Task.Delay(TimeSpan.FromSeconds(2));

    // About two thirds of the throws land inside the tolerance.
    var spread = lineup.Tolerance * (Random.Shared.NextDouble() < 0.67 ? 0.6 : 2.5);
    var direction = Random.Shared.NextDouble() * Math.Tau;
    var landing = lineup.Target with
    {
        X = lineup.Target.X + (float)(Math.Cos(direction) * spread),
        Y = lineup.Target.Y + (float)(Math.Sin(direction) * spread),
    };

    link!.Send(new ThrowLanded(
        lineup.LineupId, lineup.Grenade, lineup.Position,
        lineup.Angles with { Yaw = lineup.Angles.Yaw + (float)(Random.Shared.NextDouble() - 0.5) },
        lineup.Technique, landing, Arc(lineup.Position, landing)));
}

static List<WorldPoint> Arc(WorldPoint from, WorldPoint to) =>
    [.. Enumerable.Range(0, 65).Select(i =>
    {
        var t = i / 64f;
        return new WorldPoint(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, from.Z + (to.Z - from.Z) * t + 4 * 400 * t * (1 - t));
    })];
