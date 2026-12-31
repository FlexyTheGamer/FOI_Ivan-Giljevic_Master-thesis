using System.Text.Json;
using System.Text.Json.Serialization;

namespace UtilityLab.Contracts;

/// <summary>Everything that travels between the agent and the game plugin over the local WebSocket.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(LoadLineup), "loadLineup")]
[JsonDerivedType(typeof(ClearUtility), "clearUtility")]
[JsonDerivedType(typeof(PluginReady), "pluginReady")]
[JsonDerivedType(typeof(PlayersChanged), "playersChanged")]
[JsonDerivedType(typeof(ThrowLanded), "throwLanded")]
[JsonDerivedType(typeof(CommandFailed), "commandFailed")]
public abstract record PluginMessage
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        AllowOutOfOrderMetadataProperties = true,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>Returns null for anything that is not a known message.</summary>
    public static PluginMessage? FromJson(string json)
    {
        try { return JsonSerializer.Deserialize<PluginMessage>(json, Options); }
        catch (Exception exception) when (exception is JsonException or NotSupportedException) { return null; }
    }
}

// Agent to plugin

/// <summary>Puts the player on the lineup and hands over the grenade.</summary>
public sealed record LoadLineup(
    Guid LineupId,
    string Name,
    WorldPoint Position,
    ViewAngle Angles,
    GrenadeType Grenade,
    ThrowTechnique Technique,
    WorldPoint Target,
    float Tolerance) : PluginMessage;

public sealed record ClearUtility : PluginMessage;

// Plugin to agent

public sealed record PluginReady(string Map, string PluginVersion) : PluginMessage;

public sealed record PlayersChanged(int Count) : PluginMessage;

/// <summary>A thrown grenade that took effect. <paramref name="LineupId"/> is the lineup loaded at that time.</summary>
public sealed record ThrowLanded(
    Guid? LineupId,
    GrenadeType Grenade,
    WorldPoint Position,
    ViewAngle Angles,
    ThrowTechnique Technique,
    WorldPoint Landing,
    IReadOnlyList<WorldPoint> Path) : PluginMessage;

public sealed record CommandFailed(string Reason) : PluginMessage;
