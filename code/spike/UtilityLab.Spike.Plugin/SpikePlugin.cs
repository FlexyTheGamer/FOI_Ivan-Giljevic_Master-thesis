using System.Globalization;
using System.Text.Json;
using SwiftlyS2.Shared;
using SwiftlyS2.Shared.Events;
using SwiftlyS2.Shared.GameEventDefinitions;
using SwiftlyS2.Shared.GameHooks;
using SwiftlyS2.Shared.Misc;
using SwiftlyS2.Shared.Natives;
using SwiftlyS2.Shared.Players;
using SwiftlyS2.Shared.Plugins;
using SwiftlyS2.Shared.SchemaDefinitions;

namespace UtilityLab.Spike.Plugin;

/// <summary>
/// Throwaway plugin for the feasibility check: external teleport, throw capture, input record and replay.
/// </summary>
[PluginMetadata(Id = "utilitylab.spike", Name = "UtilityLab Spike", Version = "0.1.0", Author = "UtilityLab")]
public sealed class SpikePlugin(ISwiftlyCore core) : BasePlugin(core)
{
    private const uint OnGroundFlag = 1;

    private sealed class TrackedThrow
    {
        public required uint Index;
        public required string Type;
        public required int StartTick;
        public int PlayerId = -1;
        public bool IsBot;
        public object? Player;
        public float[]? InitialPosition;
        public float[]? InitialVelocity;
        public readonly List<float[]> Path = [];
    }

    private sealed record SubtickStep(ulong Button, bool Pressed, float When, float Forward, float Left, float Pitch, float Yaw);

    private sealed record InputFrame(
        ulong Buttons1, ulong Buttons2, ulong Buttons3,
        float Pitch, float Yaw,
        float Forward, float Left, float Up,
        int Attack1History,
        SubtickStep[] Subticks,
        float[]? Position = null);

    private sealed class Recording
    {
        public required float[] Position { get; init; }
        public required float[] Angles { get; init; }
        public List<InputFrame> Frames { get; init; } = [];
    }

    private readonly Dictionary<uint, TrackedThrow> _throws = [];
    private readonly Dictionary<int, float[]> _lastGroundPosition = [];
    private readonly Dictionary<int, long> _usercmdCounts = [];
    private uint _lastRecordedCommand;

    private HarnessLink? _link;
    private int _tick;

    private Recording? _recording;
    private int _recordingPlayer = -1;
    private bool _isRecording;
    private int _replayPlayer = -1;
    private int _replayFrame;
    private float _replayMaxHeight;
    private float _replayDistance;

    public override void Load(bool hotReload)
    {
        _link = new HarnessLink(
            new Uri("ws://127.0.0.1:27600/plugin"),
            onMessage: json => Core.Scheduler.NextTick(() => HandleSafely(json)),
            onConnected: () => Send("plugin.ready", new { hotReload }));

        Core.Event.OnTick += OnTick;
        Core.Event.OnEntitySpawned += OnEntitySpawned;
        Core.Event.OnMapLoad += OnMapLoad;
        Core.Event.OnClientPutInServer += OnClientPutInServer;
        Core.GameHooks.Controller.ProcessUsercmds.Pre += OnUsercmds;
        Core.GameHooks.Controller.SimulateUserCommands.Pre += OnSimulate;
        Core.GameHooks.Movement.PlayerMove.Pre += OnMove;
        Core.GameHooks.Movement.PlayerMove.Post += OnMoved;
        Core.GameHooks.Controller.SimulateUserCommands.Post += OnSimulated;

        Core.GameEvent.HookPost<EventSmokegrenadeDetonate>(e => Landed((uint)e.EntityID, e.X, e.Y, e.Z));
        Core.GameEvent.HookPost<EventFlashbangDetonate>(e => Landed((uint)e.EntityID, e.X, e.Y, e.Z));
        Core.GameEvent.HookPost<EventHegrenadeDetonate>(e => Landed((uint)e.EntityID, e.X, e.Y, e.Z));

        _link.Start();
    }

    public override void Unload()
    {
        Core.Event.OnTick -= OnTick;
        Core.Event.OnEntitySpawned -= OnEntitySpawned;
        Core.Event.OnMapLoad -= OnMapLoad;
        Core.Event.OnClientPutInServer -= OnClientPutInServer;
        Core.GameHooks.Controller.ProcessUsercmds.Pre -= OnUsercmds;
        Core.GameHooks.Controller.SimulateUserCommands.Pre -= OnSimulate;
        Core.GameHooks.Movement.PlayerMove.Pre -= OnMove;
        Core.GameHooks.Movement.PlayerMove.Post -= OnMoved;
        Core.GameHooks.Controller.SimulateUserCommands.Post -= OnSimulated;
        _link?.Dispose();
    }

    // ---- commands from the harness -------------------------------------------------------------

    private void HandleSafely(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            Handle(document.RootElement);
        }
        catch (Exception exception)
        {
            Send("error", new { message = exception.Message, at = exception.StackTrace?.Split('\n').FirstOrDefault()?.Trim() });
        }
    }

    private void Handle(JsonElement message)
    {
        var command = message.GetProperty("cmd").GetString();
        switch (command)
        {
            case "state":
                SendState();
                break;

            case "teleport":
            {
                var player = Target(message);
                PlacePlayer(player, ToVector(message.GetProperty("position")), ToAngle(message.GetProperty("angles")));
                Send("teleported", new { player = player.PlayerID });
                break;
            }

            case "give":
            {
                var pawn = Target(message).RequiredPlayerPawn;
                var item = message.GetProperty("item").GetString() switch
                {
                    "smoke" => "weapon_smokegrenade",
                    "flash" => "weapon_flashbang",
                    "he" => "weapon_hegrenade",
                    var other => throw new ArgumentException($"Unknown item '{other}'."),
                };
                pawn.ItemServices?.GiveItem(item);
                pawn.WeaponServices?.SelectWeaponByDesignerName(item);
                Send("given", new { item });
                break;
            }

            case "emit":
            {
                // Launches a projectile directly, without any player input.
                var projectile = Core.Game.EmitSmokeGrenade(
                    ToVector(message.GetProperty("position")),
                    new QAngle(0, 0, 0),
                    ToVector(message.GetProperty("velocity")),
                    Team.T,
                    null);
                Send("emitted", new { index = projectile.Index });
                break;
            }

            case "chat":
                Core.PlayerManager.SendChat(message.GetProperty("text").GetString() ?? "");
                break;

            case "add_bot":
                Core.Engine.ExecuteCommand("bot_add_t");
                break;

            case "record_start":
            {
                var player = Target(message);
                var pawn = player.RequiredPlayerPawn;
                _recording = new Recording { Position = ToArray(pawn.AbsOrigin), Angles = ToArray(pawn.EyeAngles) };
                _recordingPlayer = player.PlayerID;
                _lastRecordedCommand = 0;
                _isRecording = true;
                Send("record.started", new { player = player.PlayerID });
                break;
            }

            case "load_recording":
                // Input built outside the game, used to test replay without a human recording.
                _isRecording = false;
                _recording = message.GetProperty("recording").Deserialize<Recording>(JsonOptions);
                Send("record.loaded", new { frames = _recording?.Frames.Count });
                break;

            case "record_stop":
                _isRecording = false;
                Send("record.stopped", new { frames = _recording?.Frames.Count, recording = _recording });
                break;

            case "replay":
            {
                if (_recording is null || _isRecording) throw new InvalidOperationException("No finished recording.");
                var player = Target(message);
                PlacePlayer(
                    player,
                    new Vector(_recording.Position[0], _recording.Position[1], _recording.Position[2]),
                    new QAngle(_recording.Angles[0], _recording.Angles[1], 0));
                _replayFrame = 0;
                _replayMaxHeight = 0;
                _replayDistance = 0;
                _replayPlayer = player.PlayerID;
                Send("replay.started", new { player = player.PlayerID, frames = _recording.Frames.Count });
                break;
            }

            default:
                throw new ArgumentException($"Unknown command '{command}'.");
        }
    }

    /// <summary>
    /// Moves a player and sets the view separately. A pitch passed to Teleport also tilts the body,
    /// which looks wrong and shifts the point the grenade is thrown from.
    /// </summary>
    private static void PlacePlayer(IPlayer player, Vector position, QAngle angle)
    {
        player.Teleport(position, new QAngle(0, angle.Yaw, 0), new Vector(0, 0, 0));
        SetView(player, angle);
    }

    private static void SetView(IPlayer player, QAngle angle)
    {
        if (player.IsFakeClient)
        {
            if (player.PlayerPawn is { } pawn) pawn.EyeAngles = angle;
            return;
        }

        player.ExecuteCommand(string.Create(CultureInfo.InvariantCulture, $"setang {angle.Pitch} {angle.Yaw} 0"));
    }

    private IPlayer Target(JsonElement message)
    {
        if (message.TryGetProperty("player", out var id))
            return Core.PlayerManager.GetPlayer(id.GetInt32()) ?? throw new InvalidOperationException("No such player.");

        return Core.PlayerManager.GetAlive().FirstOrDefault(p => !p.IsFakeClient)
            ?? throw new InvalidOperationException("No living human player.");
    }

    private void SendState() => Send("state", new
    {
        tick = _tick,
        tracked = _throws.Values.Select(t => new { t.Index, t.Type, points = t.Path.Count, last = t.Path.LastOrDefault() }).ToArray(),
        usercmds = _usercmdCounts,
        players = Core.PlayerManager.GetAllValidPlayers().Select(p => new
        {
            id = p.PlayerID,
            name = p.Name,
            bot = p.IsFakeClient,
            alive = p.IsAlive,
            body = p.IsAlive && p.PlayerPawn?.AbsRotation is { } body ? new[] { body.Pitch, body.Yaw, body.Roll } : null,
            weapon = p.IsAlive ? p.PlayerPawn?.WeaponServices?.ActiveWeapon.Value?.DesignerName : null,
            position = p.IsAlive ? ToArray(p.PlayerPawn?.AbsOrigin) : null,
            angles = p.IsAlive && p.PlayerPawn is { } pawn ? ToArray(pawn.EyeAngles) : null,
        }).ToArray(),
    });

    // ---- throw capture -------------------------------------------------------------------------

    private void OnEntitySpawned(IOnEntitySpawnedEvent spawned)
    {
        var name = spawned.Entity.DesignerName;
        if (name is null || !name.EndsWith("_projectile", StringComparison.Ordinal)) return;

        var index = spawned.Entity.Index;
        _throws[index] = new TrackedThrow { Index = index, Type = name, StartTick = _tick };
    }

    private void OnTick()
    {
        _tick++;

        foreach (var player in Core.PlayerManager.GetAlive())
        {
            var pawn = player.PlayerPawn;
            if (player.PlayerID == _replayPlayer && _recording is not null && pawn?.AbsOrigin is { } at)
            {
                _replayMaxHeight = Math.Max(_replayMaxHeight, at.Z - _recording.Position[2]);
                _replayDistance = Math.Max(_replayDistance, MathF.Sqrt(MathF.Pow(at.X - _recording.Position[0], 2) + MathF.Pow(at.Y - _recording.Position[1], 2)));
            }

            if (pawn is not null && (pawn.Flags & OnGroundFlag) != 0) _lastGroundPosition[player.PlayerID] = ToArray(pawn.AbsOrigin);
        }

        foreach (var tracked in _throws.Values.ToArray())
        {
            var projectile = Core.EntitySystem.GetEntityByIndex<CBaseCSGrenadeProjectile>(tracked.Index);
            if (projectile is null || !projectile.IsValid || projectile.DesignerName != tracked.Type)
            {
                _throws.Remove(tracked.Index);
                continue;
            }

            if (tracked.InitialPosition is null) CaptureStart(tracked, projectile);
            tracked.Path.Add(ToArray(projectile.AbsOrigin));

            // The detonate event is not raised for a grenade without a thrower, so smokes are read from the entity.
            if (projectile.DesignerName == "smokegrenade_projectile")
            {
                var smoke = projectile.As<CSmokeGrenadeProjectile>();
                if (smoke.DidSmokeEffect) Landed(tracked.Index, smoke.SmokeDetonationPos.X, smoke.SmokeDetonationPos.Y, smoke.SmokeDetonationPos.Z);
            }
        }
    }

    private void CaptureStart(TrackedThrow tracked, CBaseCSGrenadeProjectile projectile)
    {
        tracked.InitialPosition = ToArray(projectile.InitialPosition);
        tracked.InitialVelocity = ToArray(projectile.InitialVelocity);

        var pawn = projectile.Thrower.Value;
        var player = pawn?.ToPlayer();
        if (pawn is null || player is null) return;

        tracked.PlayerId = player.PlayerID;
        tracked.IsBot = player.IsFakeClient;
        tracked.Player = new
        {
            id = player.PlayerID,
            bot = player.IsFakeClient,
            position = ToArray(pawn.AbsOrigin),
            lastGroundPosition = _lastGroundPosition.GetValueOrDefault(player.PlayerID),
            angles = ToArray(pawn.EyeAngles),
            velocity = ToArray(pawn.AbsVelocity),
            onGround = (pawn.Flags & OnGroundFlag) != 0,
            buttons = (ulong)player.PressedButtons,
        };
    }

    private HookResult Landed(uint index, float x, float y, float z)
    {
        if (!_throws.Remove(index, out var tracked)) return HookResult.Continue;

        Send("throw.landed", new
        {
            type = tracked.Type,
            player = tracked.Player,
            initialPosition = tracked.InitialPosition,
            initialVelocity = tracked.InitialVelocity,
            landing = new[] { x, y, z },
            ticks = _tick - tracked.StartTick,
            path = tracked.Path,
        });
        return HookResult.Continue;
    }

    // ---- input record and replay ---------------------------------------------------------------

    private void OnUsercmds(ref ProcessUsercmdsPreContext context)
    {
        var playerId = context.Params.Player.PlayerID;
        _usercmdCounts[playerId] = _usercmdCounts.GetValueOrDefault(playerId) + context.Params.Usercmds.Count;

        foreach (var usercmd in context.Params.Usercmds)
        {
            if (_isRecording && playerId == _recordingPlayer) Record(usercmd, context.Params.Player);
            else if (playerId == _replayPlayer) Replay(usercmd, context.Params.Player);
        }
    }

    // The bot logic turns the view between our input and its use, so the recorded view is set again around it.
    private void OnSimulate(ref SimulateUserCommandsPreContext context) => HoldReplayView(context.Params.Player);

    private void OnSimulated(ref SimulateUserCommandsPostContext context) => HoldReplayView(context.Params.Player);

    private void OnMove(ref PlayerMoveMovementPreContext context)
    {
        if (ReplayView(context.Params.Player) is { } view)
        {
            context.Params.MoveData.ViewAngles = view;
            context.Params.MoveData.AbsViewAngles = view;
        }
        HoldReplayView(context.Params.Player);
    }

    private void OnMoved(ref PlayerMoveMovementPostContext context) => HoldReplayView(context.Params.Player);

    private void HoldReplayView(IPlayer player)
    {
        if (ReplayView(player) is { } view) SetView(player, view);
    }

    private QAngle? ReplayView(IPlayer player)
    {
        if (player.PlayerID != _replayPlayer || !player.IsFakeClient || _recording is null || _recording.Frames.Count == 0) return null;
        var frame = _recording.Frames[Math.Clamp(_replayFrame - 1, 0, _recording.Frames.Count - 1)];
        return new QAngle(frame.Pitch, frame.Yaw, 0);
    }

    private void Record(IUserCmd usercmd, IPlayer player)
    {
        // Clients resend recent commands in case a packet was lost.
        if (usercmd.CommandNumber <= _lastRecordedCommand) return;
        _lastRecordedCommand = usercmd.CommandNumber;

        var command = usercmd.CSGOUserCmd;
        var input = command.Base;
        _recording!.Frames.Add(new InputFrame(
            input.ButtonsPb.Buttonstate1, input.ButtonsPb.Buttonstate2, input.ButtonsPb.Buttonstate3,
            input.Viewangles.Pitch, input.Viewangles.Yaw,
            input.Forwardmove, input.Leftmove, input.Upmove,
            command.Attack1StartHistoryIndex,
            input.SubtickMoves.Select(s => new SubtickStep(
                s.Button, s.Pressed, s.When, s.AnalogForwardDelta, s.AnalogLeftDelta, s.PitchDelta, s.YawDelta)).ToArray(),
            ToArray(player.PlayerPawn?.AbsOrigin)));
    }

    private void Replay(IUserCmd usercmd, IPlayer player)
    {
        if (_recording is null || _replayFrame >= _recording.Frames.Count)
        {
            _replayPlayer = -1;
            Send("replay.finished", new { frames = _replayFrame, maxHeight = _replayMaxHeight, distance = _replayDistance });
            return;
        }

        var frame = _recording.Frames[_replayFrame++];
        var command = usercmd.CSGOUserCmd;
        var input = command.Base;

        input.ButtonsPb.Buttonstate1 = frame.Buttons1;
        input.ButtonsPb.Buttonstate2 = frame.Buttons2;
        input.ButtonsPb.Buttonstate3 = frame.Buttons3;

        // The engine reads the held buttons from this copy; without it a bot releases the grenade right away.
        usercmd.ButtonState.ButtonPressed = (GameButtonFlags)frame.Buttons1;
        usercmd.ButtonState.ButtonChanged = (GameButtonFlags)frame.Buttons2;
        usercmd.ButtonState.ButtonScroll = (GameButtonFlags)frame.Buttons3;
        input.Viewangles = new QAngle(frame.Pitch, frame.Yaw, 0);
        foreach (var entry in command.InputHistory) entry.ViewAngles = new QAngle(frame.Pitch, frame.Yaw, 0);

        // The game keeps steering a bot's view, so the pawn has to be turned as well.
        if (player.IsFakeClient) SetView(player, new QAngle(frame.Pitch, frame.Yaw, 0));
        input.Forwardmove = frame.Forward;
        input.Leftmove = frame.Left;
        input.Upmove = frame.Up;
        command.Attack1StartHistoryIndex = frame.Attack1History;

        input.SubtickMoves.Clear();
        foreach (var step in frame.Subticks)
        {
            var target = input.SubtickMoves.Add();
            target.Button = step.Button;
            target.Pressed = step.Pressed;
            target.When = step.When;
            target.AnalogForwardDelta = step.Forward;
            target.AnalogLeftDelta = step.Left;
            target.PitchDelta = step.Pitch;
            target.YawDelta = step.Yaw;
        }
    }

    // ---- helpers -------------------------------------------------------------------------------

    private void OnMapLoad(IOnMapLoadEvent loaded)
    {
        _throws.Clear();
        _lastGroundPosition.Clear();
        Send("map.loaded", new { map = loaded.MapName });
    }

    private void OnClientPutInServer(IOnClientPutInServerEvent joined) =>
        Send("player.joined", new { player = joined.PlayerId, kind = joined.Kind.ToString() });

    private void Send(string type, object data) =>
        _link?.Send(JsonSerializer.Serialize(new { type, at = DateTimeOffset.UtcNow, data }, JsonOptions));

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static Vector ToVector(JsonElement value) => new(value[0].GetSingle(), value[1].GetSingle(), value[2].GetSingle());

    private static QAngle ToAngle(JsonElement value) => new(value[0].GetSingle(), value[1].GetSingle(), 0);

    private static float[] ToArray(Vector? value) => value is { } v ? [v.X, v.Y, v.Z] : [];

    private static float[] ToArray(QAngle value) => [value.Pitch, value.Yaw];
}
