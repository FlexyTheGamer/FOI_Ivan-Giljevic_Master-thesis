using UtilityLab.Contracts;

namespace UtilityLab.Plugin;

/// <summary>
/// All that UtilityLab needs from the game. The plugin framework is only used behind this interface,
/// so it can be replaced when a game update breaks it. Members are called on the game thread.
/// </summary>
public interface IPracticeGame
{
    /// <summary>A grenade thrown by the player took effect. The lineup id is not filled in.</summary>
    event Action<ThrowLanded> ThrowLanded;

    event Action<int> PlayerCountChanged;

    int PlayerCount { get; }

    /// <summary>Moves the player, turns the view and hands over the grenade. False when nobody is alive.</summary>
    bool PlacePlayer(WorldPoint position, ViewAngle angles, GrenadeType grenade);

    void ClearUtility();

    void Say(string text);

    /// <summary>Runs an action on the game thread.</summary>
    void Run(Action action);
}
