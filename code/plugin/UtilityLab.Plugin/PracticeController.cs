using UtilityLab.Contracts;

namespace UtilityLab.Plugin;

/// <summary>Turns messages from the agent into actions in the game, and throws into messages for the agent.</summary>
public sealed class PracticeController
{
    private readonly IPracticeGame _game;
    private readonly Action<PluginMessage> _send;
    private LoadLineup? _lineup;

    public PracticeController(IPracticeGame game, Action<PluginMessage> send)
    {
        (_game, _send) = (game, send);
        game.ThrowLanded += OnThrowLanded;
        game.PlayerCountChanged += count => send(new PlayersChanged(count));
    }

    public void Handle(PluginMessage message)
    {
        switch (message)
        {
            case LoadLineup lineup:
                if (!_game.PlacePlayer(lineup.Position, lineup.Angles, lineup.Grenade))
                {
                    _send(new CommandFailed("Join the server and pick a team first."));
                    return;
                }
                _lineup = lineup;
                _game.Say($"{lineup.Name}: {Describe(lineup.Technique)}");
                break;

            case ClearUtility:
                _game.ClearUtility();
                break;
        }
    }

    private void OnThrowLanded(ThrowLanded thrown)
    {
        _send(thrown with { LineupId = _lineup?.LineupId });
        if (_lineup is not { } lineup || lineup.Grenade != thrown.Grenade) return;

        var result = ThrowEvaluation.Of(thrown, lineup.Position, lineup.Angles, lineup.Technique, lineup.Target, lineup.Tolerance);
        _game.Say(result.WithinTolerance
            ? $"Good! {result.Distance:0} units from the target."
            : $"Missed by {result.Distance:0} units (allowed {lineup.Tolerance:0}).{(result.TechniqueMatches ? "" : $" This one is a {Describe(lineup.Technique)}.")}");
    }

    private static string Describe(ThrowTechnique technique) => technique switch
    {
        ThrowTechnique.JumpThrow => "jump throw",
        ThrowTechnique.CrouchThrow => "crouched throw",
        ThrowTechnique.RunThrow => "running throw",
        _ => "standing throw",
    };
}
