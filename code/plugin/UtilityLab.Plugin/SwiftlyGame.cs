using System.Globalization;
using SwiftlyS2.Shared;
using SwiftlyS2.Shared.Events;
using SwiftlyS2.Shared.GameEventDefinitions;
using SwiftlyS2.Shared.Misc;
using SwiftlyS2.Shared.Natives;
using SwiftlyS2.Shared.Players;
using SwiftlyS2.Shared.SchemaDefinitions;
using UtilityLab.Contracts;

namespace UtilityLab.Plugin;

/// <summary>The practice game on top of SwiftlyS2.</summary>
public sealed class SwiftlyGame : IPracticeGame, IDisposable
{
    private const uint OnGroundFlag = 1 << 0;
    private const uint DuckingFlag = 1 << 1;
    private const float RunningSpeed = 100; // units per second

    private static readonly Dictionary<string, GrenadeType> Projectiles = new()
    {
        ["smokegrenade_projectile"] = GrenadeType.Smoke,
        ["flashbang_projectile"] = GrenadeType.Flash,
        ["hegrenade_projectile"] = GrenadeType.HighExplosive,
        ["molotov_projectile"] = GrenadeType.Molotov,
    };

    private sealed class Flight(GrenadeType grenade, string entity)
    {
        public GrenadeType Grenade { get; } = grenade;
        public string Entity { get; } = entity;
        public bool Started { get; set; }
        public bool ByPlayer { get; set; }
        public WorldPoint Position { get; set; }
        public ViewAngle Angles { get; set; }
        public ThrowTechnique Technique { get; set; }
        public List<WorldPoint> Path { get; } = [];
    }

    private readonly ISwiftlyCore _core;
    private readonly Dictionary<uint, Flight> _flights = [];
    private readonly Dictionary<int, WorldPoint> _lastGroundPosition = [];
    private readonly List<Guid> _gameEvents = [];
    private int _playerCount;

    public event Action<ThrowLanded>? ThrowLanded;
    public event Action<int>? PlayerCountChanged;

    public SwiftlyGame(ISwiftlyCore core)
    {
        _core = core;
        core.Event.OnTick += OnTick;
        core.Event.OnEntitySpawned += OnEntitySpawned;
        core.Event.OnMapLoad += OnMapLoad;
        _gameEvents.Add(core.GameEvent.HookPost<EventFlashbangDetonate>(e => Finish((uint)e.EntityID, new WorldPoint(e.X, e.Y, e.Z))));
        _gameEvents.Add(core.GameEvent.HookPost<EventHegrenadeDetonate>(e => Finish((uint)e.EntityID, new WorldPoint(e.X, e.Y, e.Z))));
        _gameEvents.Add(core.GameEvent.HookPost<EventInfernoStartburn>(OnFireStarted));
    }

    public void Dispose()
    {
        _core.Event.OnTick -= OnTick;
        _core.Event.OnEntitySpawned -= OnEntitySpawned;
        _core.Event.OnMapLoad -= OnMapLoad;
        foreach (var hook in _gameEvents) _core.GameEvent.Unhook(hook);
    }

    public int PlayerCount => _playerCount;

    public void Run(Action action) => _core.Scheduler.NextTick(action);

    public void Say(string text) => _core.PlayerManager.SendChat($"[UtilityLab] {text}");

    public bool PlacePlayer(WorldPoint position, ViewAngle angles, GrenadeType grenade)
    {
        if (_core.PlayerManager.GetAlive().FirstOrDefault(p => !p.IsFakeClient) is not { PlayerPawn: { } pawn } player) return false;

        // A pitch given to Teleport tilts the body as well, which shifts the point the grenade leaves from.
        player.Teleport(new Vector(position.X, position.Y, position.Z), new QAngle(0, angles.Yaw, 0), new Vector(0, 0, 0));
        player.ExecuteCommand(string.Create(CultureInfo.InvariantCulture, $"setang {angles.Pitch} {angles.Yaw} 0"));

        var weapon = grenade switch
        {
            GrenadeType.Smoke => "weapon_smokegrenade",
            GrenadeType.Flash => "weapon_flashbang",
            GrenadeType.HighExplosive => "weapon_hegrenade",
            _ => player.Controller.Team == Team.CT ? "weapon_incgrenade" : "weapon_molotov",
        };
        if (pawn.WeaponServices is { } weapons)
        {
            if (weapons.MyValidWeapons.All(w => w.DesignerName != weapon)) pawn.ItemServices?.GiveItem(weapon);
            weapons.SelectWeaponByDesignerName(weapon);
        }
        return true;
    }

    public void ClearUtility()
    {
        _flights.Clear();
        foreach (var name in Projectiles.Keys.Append("inferno"))
        foreach (var entity in _core.EntitySystem.GetAllEntitiesByDesignerName<CBaseEntity>(name).ToList())
            entity.Despawn();
    }

    private void OnMapLoad(IOnMapLoadEvent loaded)
    {
        _flights.Clear();
        _lastGroundPosition.Clear();
    }

    private void OnEntitySpawned(IOnEntitySpawnedEvent spawned)
    {
        if (spawned.Entity.DesignerName is { } name && Projectiles.TryGetValue(name, out var grenade))
            _flights[spawned.Entity.Index] = new Flight(grenade, name);
    }

    private void OnTick()
    {
        var humans = 0;
        foreach (var player in _core.PlayerManager.GetAllValidPlayers())
        {
            if (player.IsFakeClient) continue;
            humans++;
            // A jump throw starts where the player last stood, not where the grenade was released.
            if (player.IsAlive && player.PlayerPawn is { } pawn && (pawn.Flags & OnGroundFlag) != 0 && pawn.AbsOrigin is { } origin)
                _lastGroundPosition[player.PlayerID] = ToPoint(origin);
        }
        if (humans != _playerCount)
        {
            _playerCount = humans;
            PlayerCountChanged?.Invoke(humans);
        }

        foreach (var (index, flight) in _flights.ToArray())
        {
            var projectile = _core.EntitySystem.GetEntityByIndex<CBaseCSGrenadeProjectile>(index);
            if (projectile is null || !projectile.IsValid || projectile.DesignerName != flight.Entity)
            {
                // A fire is reported after its projectile is gone, so that flight has to wait a moment.
                if (flight.Grenade != GrenadeType.Molotov || flight.Path.Count == 0) _flights.Remove(index);
                continue;
            }

            if (!flight.Started) Start(flight, projectile);
            if (projectile.AbsOrigin is { } position) flight.Path.Add(ToPoint(position));

            // The detonate event of a smoke is not reliable, the entity itself is.
            if (flight.Grenade == GrenadeType.Smoke && projectile.As<CSmokeGrenadeProjectile>() is { DidSmokeEffect: true } smoke)
                Finish(index, ToPoint(smoke.SmokeDetonationPos));
        }
    }

    private void Start(Flight flight, CBaseCSGrenadeProjectile projectile)
    {
        flight.Started = true;
        if (projectile.Thrower.Value is not { } pawn || pawn.ToPlayer() is not { IsFakeClient: false } player) return;

        flight.ByPlayer = true;
        flight.Angles = new ViewAngle(pawn.EyeAngles.Pitch, pawn.EyeAngles.Yaw);
        flight.Position = _lastGroundPosition.TryGetValue(player.PlayerID, out var ground) ? ground
            : pawn.AbsOrigin is { } origin ? ToPoint(origin) : default;

        var velocity = pawn.AbsVelocity;
        flight.Technique = (pawn.Flags & OnGroundFlag) == 0 ? ThrowTechnique.JumpThrow
            : (pawn.Flags & DuckingFlag) != 0 ? ThrowTechnique.CrouchThrow
            : MathF.Sqrt(velocity.X * velocity.X + velocity.Y * velocity.Y) > RunningSpeed ? ThrowTechnique.RunThrow
            : ThrowTechnique.Standing;
    }

    private HookResult OnFireStarted(EventInfernoStartburn fire)
    {
        // The event names the fire, not the grenade, so the molotov that ended closest is taken.
        var place = new WorldPoint(fire.X, fire.Y, fire.Z);
        var closest = _flights.Where(f => f.Value is { Grenade: GrenadeType.Molotov, Path.Count: > 0 })
            .OrderBy(f => f.Value.Path[^1].DistanceTo(place)).Select(f => (uint?)f.Key).FirstOrDefault();
        return closest is { } index ? Finish(index, place) : HookResult.Continue;
    }

    private HookResult Finish(uint index, WorldPoint landing)
    {
        if (_flights.Remove(index, out var flight) && flight.ByPlayer)
            ThrowLanded?.Invoke(new ThrowLanded(null, flight.Grenade, flight.Position, flight.Angles, flight.Technique, landing, flight.Path));
        return HookResult.Continue;
    }

    private static WorldPoint ToPoint(Vector vector) => new(vector.X, vector.Y, vector.Z);
}
