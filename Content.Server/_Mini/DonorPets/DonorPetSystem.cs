// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Linq;
using System.Threading.Tasks;
using Content.Server._Mini.AntagTokens;
using Content.Server.Database;
using Content.Server.NPC;
using Content.Server.NPC.Systems;
using Content.Shared._Mini.DonorPets;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Nyanotrasen.Holograms;
using Content.Shared.Physics;
using Robust.Server.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Mini.DonorPets;

/// <summary>
/// Stores the donor pet choice and keeps the chosen pet next to its owner for the round.
/// </summary>
public sealed class DonorPetSystem : EntitySystem
{
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IServerDbManager _db = default!;
    [Dependency] private readonly AntagTokenSystem _donors = default!;
    [Dependency] private readonly NPCSystem _npc = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly TurfSystem _turf = default!;

    private readonly Dictionary<NetUserId, EntityUid> _active = new();
    private readonly Dictionary<EntityUid, NetUserId> _owners = new();
    private readonly HashSet<NetUserId> _spawning = new();
    private float _refreshTimer;

    private static readonly Vector2i[] AdjacentTileOffsets =
    [
        new(1, 0),
        new(-1, 0),
        new(0, 1),
        new(0, -1),
    ];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<DonorPetOpenRequestEvent>(OnOpenRequest);
        SubscribeNetworkEvent<DonorPetSelectRequestEvent>(OnSelectRequest);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<DonorPetComponent, EntityTerminatingEvent>(OnPetTerminating);
        SubscribeLocalEvent<DonorPetComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _refreshTimer += frameTime;
        if (_refreshTimer < 0.25f)
            return;

        _refreshTimer = 0f;

        var query = EntityQueryEnumerator<DonorPetComponent>();
        while (query.MoveNext(out var pet, out var comp))
        {
            // A pet spawned outside this system (admin tools, entity tests) has no owner and is not ours to cull.
            if (comp.Owner == EntityUid.Invalid)
                continue;

            if (TerminatingOrDeleted(comp.Owner) ||
                !TryComp<TransformComponent>(comp.Owner, out var ownerXform) ||
                ownerXform.MapID == MapId.Nullspace)
            {
                QueueDel(pet);
                continue;
            }

            _npc.SetBlackboard(pet, NPCBlackboard.FollowTarget, ownerXform.Coordinates);

            if (!TryComp<TransformComponent>(pet, out var petXform))
                continue;

            if (petXform.MapID != ownerXform.MapID ||
                (petXform.Coordinates.Position - ownerXform.Coordinates.Position).Length() > comp.TeleportDistance)
            {
                _transform.SetCoordinates(pet, FindPetCoordinates(ownerXform));
                _npc.WakeNPC(pet);
            }
        }
    }

    /// <summary>
    /// Picks a free floor tile next to the owner so the pet never lands on the owner's tile, where its
    /// flammable fixture would instantly ignite them. The farthest neighbour is preferred so a burning
    /// pet still does not overlap the owner when the owner stands near a tile edge. Falls back to the
    /// owner's coordinates when there is no grid, or no free neighbor (space, walls, etc.).
    /// </summary>
    private EntityCoordinates FindPetCoordinates(TransformComponent ownerXform)
    {
        var fallback = ownerXform.Coordinates;
        if (ownerXform.GridUid is not { } gridUid ||
            !TryComp<MapGridComponent>(gridUid, out var grid) ||
            !_map.TryGetTileRef(gridUid, grid, ownerXform.Coordinates, out var ownerTile))
        {
            return fallback;
        }

        var ownerPos = _transform.GetWorldPosition(ownerXform);
        var ownerTileIndices = ownerTile.GridIndices;
        EntityCoordinates? best = null;
        var bestDistance = -1f;

        foreach (var offset in AdjacentTileOffsets)
        {
            var candidateIndices = ownerTileIndices + offset;
            if (!_map.TryGetTileRef(gridUid, grid, candidateIndices, out var candidateTile) ||
                candidateTile.Tile.IsEmpty ||
                _turf.IsTileBlocked(candidateTile, CollisionGroup.MobMask))
            {
                continue;
            }

            var candidate = _map.GridTileToLocal(gridUid, grid, candidateIndices);
            var distance = (_transform.ToWorldPosition(candidate) - ownerPos).LengthSquared();
            if (distance > bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best ?? fallback;
    }

    private async void OnOpenRequest(DonorPetOpenRequestEvent _, EntitySessionEventArgs args)
    {
        var state = await BuildStateAsync(args.SenderSession.UserId);
        RaiseNetworkEvent(new DonorPetStateEvent(state), args.SenderSession);
    }

    private async void OnSelectRequest(DonorPetSelectRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var userId = session.UserId;
        var level = _donors.GetEffectiveSponsorLevel(userId);
        string? error = null;

        if (level <= 0)
        {
            error = Loc.GetString("donor-pet-error-no-donor");
        }
        else if (string.IsNullOrEmpty(ev.PetId))
        {
            if (!await TrySavePetAsync(userId, null))
                error = Loc.GetString("donor-pet-error-db");
            RemovePet(userId);
        }
        else if (!_prototypes.TryIndex<DonorPetPrototype>(ev.PetId, out var proto))
        {
            error = Loc.GetString("donor-pet-error-unknown");
        }
        else if (proto.Tier > level)
        {
            error = Loc.GetString("donor-pet-error-tier");
        }
        else
        {
            if (await TrySavePetAsync(userId, proto.ID))
            {
                await RespawnPetAsync(userId, session.AttachedEntity);
            }
            else
            {
                error = Loc.GetString("donor-pet-error-db");
            }
        }

        var state = await BuildStateAsync(userId, error);
        RaiseNetworkEvent(new DonorPetStateEvent(state), session);
    }

    private async Task<DonorPetState> BuildStateAsync(NetUserId userId, string? error = null)
    {
        var level = _donors.GetEffectiveSponsorLevel(userId);
        string? selected = null;

        try
        {
            selected = await _db.GetPlayerDonorPet(userId.UserId);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load donor pet for {userId}: {e}");
            error ??= Loc.GetString("donor-pet-error-db");
        }

        if (!string.IsNullOrEmpty(selected) &&
            (!_prototypes.TryIndex<DonorPetPrototype>(selected, out var selectedProto) || selectedProto.Tier > level))
        {
            selected = null;
        }

        var pets = _prototypes.EnumeratePrototypes<DonorPetPrototype>()
            .OrderBy(p => p.Order)
            .ThenBy(p => p.ID)
            .Select(proto => new DonorPetEntry(
                proto.ID,
                proto.Tier,
                level > 0 && proto.Tier <= level,
                proto.ID == selected))
            .ToList();

        return new DonorPetState(level, selected, pets, error);
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        _ = RespawnPetAsync(ev.Player.UserId, ev.Mob);
    }

    private async Task RespawnPetAsync(NetUserId userId, EntityUid? mob)
    {
        if (!_spawning.Add(userId))
            return;

        try
        {
            await SpawnPetCoreAsync(userId, mob);
        }
        finally
        {
            _spawning.Remove(userId);
        }
    }

    private async Task SpawnPetCoreAsync(NetUserId userId, EntityUid? mob)
    {
        RemovePet(userId);

        if (mob == null ||
            HasComp<GhostComponent>(mob.Value) ||
            !_players.TryGetSessionById(userId, out var session) ||
            session.AttachedEntity != mob)
        {
            return;
        }

        var level = _donors.GetEffectiveSponsorLevel(userId);
        if (level <= 0)
            return;

        string? petId;
        try
        {
            petId = await _db.GetPlayerDonorPet(userId.UserId);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load donor pet for {userId}: {e}");
            return;
        }

        if (string.IsNullOrEmpty(petId) ||
            !_prototypes.TryIndex<DonorPetPrototype>(petId, out var proto) ||
            proto.Tier > level ||
            !_prototypes.HasIndex<EntityPrototype>(proto.Pet))
        {
            return;
        }

        if (!_players.TryGetSessionById(userId, out session) || session.AttachedEntity != mob)
            return;

        if (!TryComp<TransformComponent>(mob.Value, out var xform))
            return;

        var pet = Spawn(proto.Pet, FindPetCoordinates(xform));
        var comp = EnsureComp<DonorPetComponent>(pet);
        comp.Owner = mob.Value;

        _active[userId] = pet;
        _owners[pet] = userId;

        _npc.SetBlackboard(pet, NPCBlackboard.FollowTarget, xform.Coordinates);
        _npc.WakeNPC(pet);
    }

    private async Task<bool> TrySavePetAsync(NetUserId userId, string? petId)
    {
        try
        {
            await _db.SetPlayerDonorPet(userId.UserId, petId);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to save donor pet for {userId}: {e}");
            return false;
        }
    }

    private void OnPlayerDetached(PlayerDetachedEvent ev)
    {
        if (!_active.TryGetValue(ev.Player.UserId, out var pet) ||
            !TryComp<DonorPetComponent>(pet, out var comp) ||
            comp.Owner != ev.Entity)
        {
            return;
        }

        RemovePet(ev.Player.UserId);
    }

    private void OnMobStateChanged(EntityUid uid, DonorPetComponent comp, MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || HasComp<HologramVisualsComponent>(uid))
            return;

        // The holographic shader gives the death glitch before the sprite disappears.
        EnsureComp<HologramVisualsComponent>(uid);

        // Death is only a timeout: the pet glitches away and comes back to its owner in a minute.
        Timer.Spawn(TimeSpan.FromSeconds(0.8), () =>
        {
            if (!TerminatingOrDeleted(uid))
                QueueDel(uid);
        });

        if (_owners.TryGetValue(uid, out var userId))
            Timer.Spawn(TimeSpan.FromMinutes(1), () => _ = RespawnAfterDeathAsync(userId));
        else if (_players.TryGetSessionByEntity(comp.Owner, out var session))
            Timer.Spawn(TimeSpan.FromMinutes(1), () => _ = RespawnAfterDeathAsync(session.UserId));
    }

    private async Task RespawnAfterDeathAsync(NetUserId userId)
    {
        // The owner may have chosen another pet or respawned while the timer was running.
        if (_active.TryGetValue(userId, out var active) && !TerminatingOrDeleted(active))
            return;

        if (!_players.TryGetSessionById(userId, out var session) || session.AttachedEntity is not { } mob)
            return;

        if (HasComp<GhostComponent>(mob))
            return;

        await RespawnPetAsync(userId, mob);
    }

    private void OnPetTerminating(EntityUid uid, DonorPetComponent comp, EntityTerminatingEvent args)
    {
        if (!_owners.Remove(uid, out var userId))
            return;

        if (_active.TryGetValue(userId, out var active) && active == uid)
            _active.Remove(userId);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _active.Clear();
        _owners.Clear();
    }

    private void RemovePet(NetUserId userId)
    {
        if (!_active.Remove(userId, out var pet))
            return;

        _owners.Remove(pet);

        if (!TerminatingOrDeleted(pet))
            QueueDel(pet);
    }
}
