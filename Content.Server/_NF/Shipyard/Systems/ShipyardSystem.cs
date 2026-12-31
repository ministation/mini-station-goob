// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Components;
using Content.Server.Atmos.Piping.EntitySystems;
using Content.Server._Arcane.Cleaning;
using Content.Server.Database;
using Content.Server.Destructible;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.GameTicking;
using Content.Server.Light.EntitySystems;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Server._Mini.AntagTokens;
using Content.Server._Mini.Payroll;
using Content.Server._Mini.ShipyardShop;
using Content.Server._Mini.TypanWar;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos.Components;
using Content.Shared.Buckle;
using Content.Shared.Construction.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.GameTicking;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Electronics;
using Content.Shared.Mind.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.UserInterface;
using Content.Shared._Mini.ShipyardShop;
using Content.Shared._NF.Shipyard.BUI;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._NF.Shipyard;
using Content.Shared.Shuttles.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.EntitySerialization;
using Robust.Shared.Log;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Events;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>
/// Handles personal ship purchases and round-to-round vessel storage.
/// </summary>
public sealed class ShipyardSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;
    [Dependency] private readonly AtmosphereSystem _atmosphere = default!;
    [Dependency] private readonly PayrollSystem _payroll = default!;
    [Dependency] private readonly AntagTokenSystem _donors = default!;
    [Dependency] private readonly IServerDbManager _db = default!;

    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly DestructibleSystem _destructible = default!;
    [Dependency] private readonly ThrusterSystem _thrusters = default!;
    [Dependency] private readonly ShuttleTurretTierSystem _turretTiers = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    [Dependency] private readonly SharedBuckleSystem _buckle = default!;
    [Dependency] private readonly MapLoaderSystem _mapLoader = default!;
    [Dependency] private readonly ShuttleSystem _shuttle = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly ITileDefinitionManager _tileDefs = default!;
    [Dependency] private readonly AtmosPipeColorSystem _pipeColors = default!;
    [Dependency] private readonly DeviceListSystem _deviceLists = default!;
    [Dependency] private readonly SharedDeviceLinkSystem _deviceLinks = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly IResourceManager _resources = default!;
    [Dependency] private readonly AutoCleaningSystem _autoCleaning = default!;
    [Dependency] private readonly PoweredLightSystem _poweredLight = default!;
    [Dependency] private readonly LightBulbSystem _lightBulbs = default!;
    [Dependency] private readonly ApcSystem _apc = default!;

    private readonly Dictionary<ResPath, EntityUid> _deployed = new();
    private readonly Dictionary<EntityUid, List<EvacuatedCrewMember>> _evacuatedCrew = new();
    private readonly Dictionary<EntityUid, ShuttleNumberInfo> _shuttleNumbers = new();
    private readonly HashSet<Guid> _modifying = new();
    private int _round;
    private bool _ended;
    private EntityUid? _saving;
    private int _nextShuttleNumber = 100;

    private readonly record struct EvacuatedCrewMember(EntityUid Uid, Vector2 LocalPos, Angle LocalRot);
    internal readonly HashSet<ResPath> ListedShips = new();
    internal readonly HashSet<Guid> Trading = new();

    internal bool IsBusy(Guid owner) => _modifying.Contains(owner) || Trading.Contains(owner);

    internal ResPath? TradeDestination(Guid buyer, string vesselId)
    {
        if (!_proto.TryIndex<VesselPrototype>(vesselId, out var vessel) || vessel.Abstract)
            return null;

        var owned = GetOwnedSlots(buyer);
        if (owned.ContainsKey(vesselId) || CountOwnedInFaction(owned, GetFaction(vessel.Group)) >= GetSlotLimit(buyer))
            return null;

        return Slot(buyer, vesselId);
    }

    private readonly record struct ShuttleNumberInfo(int Number, string BaseName, string NumberedName);

    private static string FormatShuttleName(string baseName, int number) =>
        $"{baseName} {number.ToString("D3", CultureInfo.InvariantCulture)}";

    private static ResPath OwnerDirectory(Guid owner) => new($"/Shipyard/{owner:N}");

    internal static ResPath Slot(Guid owner, string vessel, int slot = 0) =>
        slot == 0
            ? new($"/Shipyard/{owner:N}/{vessel}.yml")
            : new($"/Shipyard/{owner:N}/{vessel}.{slot}.yml");

    private enum ShipyardFaction : byte
    {
        Civilian,
        Security,
        Syndicate,
        Pirate,
    }

    // One slot per faction, any donation adds one and Giga Unati adds a third.
    private int GetSlotLimit(Guid owner)
    {
        var level = Math.Max(0, _donors.GetEffectiveSponsorLevel((NetUserId) owner));
        return Math.Min(3, 1 + (level >= 1 ? 1 : 0) + (level >= 5 ? 1 : 0));
    }

    private static ShipyardFaction GetFaction(VesselGroup group) => group switch
    {
        VesselGroup.Security => ShipyardFaction.Security,
        VesselGroup.Syndicate => ShipyardFaction.Syndicate,
        VesselGroup.BlackMarket => ShipyardFaction.Pirate,
        _ => ShipyardFaction.Civilian,
    };

    private static ShipyardFaction GetConsoleFaction(ShipyardConsoleComponent comp) =>
        comp.Groups.Count > 0 ? GetFaction(comp.Groups[0]) : ShipyardFaction.Civilian;

    private int CountOwnedInFaction(Dictionary<string, SortedSet<int>> owned, ShipyardFaction faction)
    {
        var count = 0;
        foreach (var (vesselId, slots) in owned)
        {
            if (_proto.TryIndex<VesselPrototype>(vesselId, out var vessel) && GetFaction(vessel.Group) == faction)
                count += slots.Count;
        }

        return count;
    }

    private static bool IsOffered(ShipyardConsoleComponent comp, VesselPrototype vessel) =>
        comp.Groups.Contains(vessel.Group);

    private static bool CanManage(ShipyardConsoleComponent comp, VesselPrototype vessel) =>
        GetFaction(vessel.Group) == GetConsoleFaction(comp);

    private static bool CanRecallStored(ShipyardConsoleComponent comp, VesselPrototype vessel) =>
        CanManage(comp, vessel) &&
        (vessel.Group != VesselGroup.Expedition || comp.Groups.Contains(VesselGroup.Expedition));

    private Dictionary<string, SortedSet<int>> GetOwnedSlots(Guid owner)
    {
        var result = new Dictionary<string, SortedSet<int>>(StringComparer.Ordinal);

        void Add(string vessel, int slot)
        {
            if (!result.TryGetValue(vessel, out var slots))
                result[vessel] = slots = new SortedSet<int>();
            slots.Add(slot);
        }

        var directory = OwnerDirectory(owner);
        if (_resources.UserData.Exists(directory) && _resources.UserData.IsDir(directory))
        {
            foreach (var entry in _resources.UserData.DirectoryEntries(directory))
            {
                if (TryParseFileName(entry, out var vessel, out var slot))
                    Add(vessel, slot);
            }
        }

        foreach (var path in _deployed.Keys)
        {
            if (TryParseSlotPath(path, owner, out var vessel, out var slot))
                Add(vessel, slot);
        }

        return result;
    }

    internal readonly record struct StoredShipFile(string Vessel, int Slot, ResPath Path);

    /// <summary>
    ///     Lists the player's vessels that are currently stored on disk (not deployed on a map).
    /// </summary>
    internal List<StoredShipFile> GetStoredShipFiles(Guid owner)
    {
        var result = new List<StoredShipFile>();
        var directory = OwnerDirectory(owner);
        if (!_resources.UserData.Exists(directory) || !_resources.UserData.IsDir(directory))
            return result;

        foreach (var entry in _resources.UserData.DirectoryEntries(directory))
        {
            if (!TryParseFileName(entry, out var vessel, out var slot))
                continue;

            var path = Slot(owner, vessel, slot);
            if (_deployed.ContainsKey(path) || !_resources.UserData.Exists(path))
                continue;

            result.Add(new StoredShipFile(vessel, slot, path));
        }

        return result;
    }

    internal static bool TryParseFileName(string fileName, out string vessel, out int slot)
    {
        vessel = string.Empty;
        slot = 0;
        if (!fileName.EndsWith(".yml", StringComparison.Ordinal))
            return false;

        var stem = fileName[..^4];
        if (stem.Length == 0)
            return false;

        var dot = stem.LastIndexOf('.');
        if (dot > 0 &&
            int.TryParse(stem.AsSpan(dot + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) &&
            parsed > 0)
        {
            vessel = stem[..dot];
            slot = parsed;
            return true;
        }

        vessel = stem;
        return true;
    }

    private static bool TryParseSlotPath(ResPath path, Guid owner, out string vessel, out int slot)
    {
        vessel = string.Empty;
        slot = 0;
        var raw = path.ToString();
        var prefix = $"/Shipyard/{owner:N}/";
        return raw.StartsWith(prefix, StringComparison.Ordinal) &&
               TryParseFileName(raw[prefix.Length..], out vessel, out slot);
    }

    private int? FindRecallSlot(Guid owner, string vessel, SortedSet<int>? ownedSlots)
    {
        if (ownedSlots == null)
            return null;

        foreach (var slot in ownedSlots)
        {
            var path = Slot(owner, vessel, slot);
            if (!_deployed.ContainsKey(path) && _resources.UserData.Exists(path))
                return slot;
        }

        return null;
    }

    private int? FindDeployedSlot(Guid owner, string vessel, SortedSet<int>? ownedSlots)
    {
        if (ownedSlots == null)
            return null;

        foreach (var slot in ownedSlots)
        {
            var path = Slot(owner, vessel, slot);
            if (_deployed.TryGetValue(path, out var ship) && Exists(ship) && !TerminatingOrDeleted(ship))
                return slot;
        }

        return null;
    }

    private string LocalizedVesselName(VesselPrototype vessel) =>
        Loc.TryGetString(vessel.Name, out var name) ? name : vessel.Name;

    private ISawmill _sawmill = default!;

    private MapId? _shipyardMap;
    private float _shuttleIndex;

    private readonly Dictionary<ResPath, BlueprintInfo?> _blueprints = new();

    private sealed class BlueprintInfo
    {
        public Dictionary<Vector2i, Tile> Tiles = new();
        public Dictionary<(Vector2i Tile, string Prototype), int> AnchoredParts = new();
        public int TotalParts;
        public double HullHp;
    }

    private const float SpawnOffsetX = 500f;
    private const float SpawnOffsetY = 1f;
    private const float SpawnBuffer = 1f;

    public override void Initialize()
    {
        base.Initialize();

        _sawmill = Logger.GetSawmill("shipyard");

        SubscribeLocalEvent<ShipyardConsoleComponent, BoundUIOpenedEvent>(OnUIOpened);
        SubscribeLocalEvent<ShipyardConsoleComponent, ShipyardConsolePurchaseMessage>(OnPurchaseMessage);
        SubscribeLocalEvent<ShipyardConsoleComponent, ShipyardConsoleSellMessage>(OnSellMessage);
        SubscribeLocalEvent<ShipyardConsoleComponent, ShipyardConsoleRepairMessage>(OnRepairMessage);
        SubscribeLocalEvent<ShipyardConsoleComponent, ShipyardConsoleUpgradeMessage>(OnUpgradeMessage);
        SubscribeLocalEvent<AfterSerializationEvent>(StripRoundLinks);
        SubscribeLocalEvent<RoundEndedEvent>(_ => SaveShips());
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<MapGridComponent, EntityTerminatingEvent>(OnGridTerminatingRestoreCrew);
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        // restartroundnow / golobby / API restart skip RoundEndedEvent but still leave the round.
        if (ev.Old == GameRunLevel.InRound && ev.New == GameRunLevel.PreRoundLobby)
            SaveShips();
    }

    private void OnGridTerminatingRestoreCrew(EntityUid uid, MapGridComponent comp, ref EntityTerminatingEvent args)
    {
        ReleaseEvacuatedCrew(uid);
    }

    /// <summary>Re-enables grid traversal for crew left on the map once their ship is gone.</summary>
    private void ReleaseEvacuatedCrew(EntityUid ship)
    {
        if (!_evacuatedCrew.Remove(ship, out var list))
            return;

        foreach (var member in list)
        {
            if (!TerminatingOrDeleted(member.Uid) && TryComp<TransformComponent>(member.Uid, out var xform))
                xform.GridTraversal = true;
        }
    }

    /// <summary>Returns crew to a still-existing ship after a failed sale or return.</summary>
    private void RestoreEvacuatedCrew(EntityUid ship)
    {
        if (!_evacuatedCrew.Remove(ship, out var list))
            return;

        var canReturn = Exists(ship) && !TerminatingOrDeleted(ship) && !EntityManager.IsQueuedForDeletion(ship);
        foreach (var member in list)
        {
            if (TerminatingOrDeleted(member.Uid) || !TryComp<TransformComponent>(member.Uid, out var xform))
                continue;

            if (canReturn)
                _transform.SetCoordinates(member.Uid, xform, new EntityCoordinates(ship, member.LocalPos), member.LocalRot);
            xform.GridTraversal = true;
        }
    }

    internal void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        foreach (var ship in _evacuatedCrew.Keys.ToList())
            ReleaseEvacuatedCrew(ship);
        _deployed.Clear();
        _shuttleNumbers.Clear();
        // Pending wallet operations release their own locks, even across a round restart.
        _round++;
        _ended = false;
        if (_shipyardMap is { } map && _map.MapExists(map))
            _map.DeleteMap(map);

        _shipyardMap = null;
        _shuttleIndex = 0f;
    }

    private MapId? EnsureShipyardMap()
    {
        if (_shipyardMap is { } existing && _map.MapExists(existing))
            return existing;

        _map.CreateMap(out var mapId);
        _map.SetPaused(mapId, false);
        _shipyardMap = mapId;
        return mapId;
    }

    private void OnUIOpened(Entity<ShipyardConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateUi(ent.Owner, args.Actor);
    }

    private async void UpdateUi(EntityUid uid, EntityUid actor)
    {
        if (!_payroll.CanUseShipyard(actor, uid, out var owner))
            return;

        if (!TryComp<ShipyardConsoleComponent>(uid, out var consoleComp))
            return;

        var telecrystals = consoleComp.Telecrystals;
        int balance;
        try
        {
            var wallet = await _db.ChangePayrollBalance(owner, telecrystals, 0);
            balance = telecrystals ? wallet?.Telecrystals ?? 0 : wallet?.Credits ?? 0;
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not read shipyard wallet: {e}");
            return;
        }

        if (!TryComp<ShipyardConsoleComponent>(uid, out var comp) || !_ui.IsUiOpen(uid, ShipyardConsoleUiKey.Shipyard, actor) ||
            !_payroll.CanUseShipyard(actor, uid, out var current) || current != owner)
            return;

        var accessGranted = true;
        if (TryComp<AccessReaderComponent>(uid, out var reader))
            accessGranted = _access.IsAllowed(actor, uid, reader);

        var state = BuildState(comp, owner, balance, accessGranted, telecrystals);
        _ui.ServerSendUiMessage(uid, ShipyardConsoleUiKey.Shipyard, state, actor);
    }

    internal ShipyardConsoleInterfaceState BuildState(ShipyardConsoleComponent comp, Guid owner, int balance,
        bool accessGranted, bool telecrystals)
    {
        var vessels = new List<ProtoId<VesselPrototype>>();
        foreach (var vessel in _proto.EnumeratePrototypes<VesselPrototype>())
        {
            if (vessel.Abstract || !IsOffered(comp, vessel))
                continue;

            vessels.Add(vessel.ID);
        }

        vessels.Sort((x, y) =>
        {
            var a = _proto.Index(x);
            var b = _proto.Index(y);
            var cmp = a.Category.CompareTo(b.Category);
            if (cmp != 0)
                return cmp;
            cmp = a.Price.CompareTo(b.Price);
            if (cmp != 0)
                return cmp;
            return string.Compare(LocalizedVesselName(a), LocalizedVesselName(b), StringComparison.OrdinalIgnoreCase);
        });

        var ownedSlots = GetOwnedSlots(owner);
        var slotLimit = GetSlotLimit(owner);
        var state = new ShipyardConsoleInterfaceState(balance, accessGranted, vessels, telecrystals,
            CountOwnedInFaction(ownedSlots, GetConsoleFaction(comp)), slotLimit);
        foreach (var (vesselId, slots) in ownedSlots)
        {
            if (!_proto.TryIndex<VesselPrototype>(vesselId, out var vessel) || !CanManage(comp, vessel))
                continue;

            foreach (var slot in slots)
            {
                var path = Slot(owner, vesselId, slot);
                var deployed = _deployed.TryGetValue(path, out var deployedShip) && Exists(deployedShip);
                double damage;
                int damagePercent;
                ShipyardShopSystem.Offer offer;
                if (deployed)
                {
                    damage = GetLiveDamage(deployedShip, vessel, out damagePercent);
                    offer = GetLiveOffer(deployedShip, vessel.Category);
                }
                else
                {
                    if (!_resources.UserData.Exists(path))
                        continue;
                    var root = ShipyardShopSystem.ReadSnapshot(_resources, path, _sawmill);
                    if (root == null)
                        continue;
                    damage = ShipyardShopSystem.GetStoredDamage(root, _proto, out var hullDamage);
                    damagePercent = GetStoredDamagePercent(root, vessel, hullDamage, damage);
                    offer = ShipyardShopSystem.Quote(root, vessel.Category);
                }

                state.Owned.Add(new ShipyardOwnedVessel(
                    vessel.ID,
                    slot,
                    deployed,
                    (int) Math.Ceiling(damage),
                    ShipyardShopSystem.ToConsoleCost(ShipyardShopSystem.GetRepairCost(damage), telecrystals),
                    offer.ShieldTier,
                    ShipyardShopSystem.ToConsoleCost(offer.ShieldCost, telecrystals),
                    offer.EngineTier,
                    offer.EngineCount,
                    ShipyardShopSystem.ToConsoleCost(offer.EngineCost, telecrystals),
                    ShipyardShopSystem.GetSellPrice(vessel, offer, telecrystals),
                    offer.ArmamentTier,
                    offer.ArmamentCount,
                    ShipyardShopSystem.ToConsoleCost(offer.ArmamentCost, telecrystals),
                    damagePercent));
            }
        }

        state.Owned.Sort((a, b) =>
        {
            var cmp = string.Compare(LocalizedVesselName(_proto.Index(a.Vessel)),
                LocalizedVesselName(_proto.Index(b.Vessel)), StringComparison.CurrentCultureIgnoreCase);
            if (cmp != 0)
                return cmp;
            cmp = string.CompareOrdinal(a.Vessel, b.Vessel);
            return cmp != 0 ? cmp : a.Slot.CompareTo(b.Slot);
        });

        return state;
    }

    private void OnPurchaseMessage(Entity<ShipyardConsoleComponent> ent, ref ShipyardConsolePurchaseMessage args)
    {
        if (args.Actor is not { Valid: true } actor || !_payroll.CanUseShipyard(actor, ent.Owner, out var owner))
            return;

        var console = ent.Owner;
        var round = _round;
        var telecrystals = ent.Comp.Telecrystals;
        if (IsBusy(owner))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-busy"));
            return;
        }

        bool CanDeliver() => round == _round && !_ended && Exists(console) &&
            _payroll.CanUseShipyard(actor, console, out var current) && current == owner;
        Order(ent, actor, owner, args, CanDeliver, (price, deliver) => _payroll.TryPurchase(actor, price, deliver, telecrystals));
    }

    internal void Order(Entity<ShipyardConsoleComponent> ent, EntityUid actor, Guid owner,
        ShipyardConsolePurchaseMessage args, Func<bool> canDeliver, Action<int, Func<bool>> pay)
    {
        if (_ended)
            return;

        var console = ent.Owner;

        if (TryComp<AccessReaderComponent>(console, out var accessReader) &&
            !_access.IsAllowed(actor, console, accessReader))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-access-denied"));
            return;
        }

        if (_timing.CurTime < ent.Comp.NextPurchaseTime)
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-please-wait"));
            return;
        }

        // Reserve the purchase slot immediately, so repeated clicks cannot buy twice.
        ent.Comp.NextPurchaseTime = _timing.CurTime + ent.Comp.PurchaseCooldown;

        if (!_proto.TryIndex(args.Vessel, out var vessel) || vessel.Abstract)
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-invalid-vessel"));
            return;
        }

        var recall = args.Recall;
        if (!recall && !IsOffered(ent.Comp, vessel))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-not-offered"));
            return;
        }

        // A deployed shuttle can be returned to any console that manages it; only recalling from
        // storage is restricted to the expedition lodge console.
        if (recall && !CanManage(ent.Comp, vessel))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-not-offered"));
            return;
        }

        var price = vessel.GetPrice(ent.Comp.Telecrystals);
        if (price <= 0)
        {
            _sawmill.Warning($"Vessel {vessel.ID} has non-positive price {price}; refusing purchase.");
            Deny(ent, actor, Loc.GetString("shipyard-console-invalid-vessel"));
            return;
        }

        var ownedAll = GetOwnedSlots(owner);
        var ownedSlots = ownedAll.GetValueOrDefault(vessel.ID);
        int? selectedSlot;
        if (recall)
        {
            selectedSlot = null;

            // The owned row sends its slot, so a deployed shuttle is returned even when another
            // copy of the same vessel is stored in a different slot.
            if (args.Slot >= 0)
            {
                var slotPath = Slot(owner, vessel.ID, args.Slot);
                if (_deployed.TryGetValue(slotPath, out var deployedShip) && Exists(deployedShip) &&
                    !TerminatingOrDeleted(deployedShip))
                {
                    ReturnDeployed(ent, actor, vessel, slotPath);
                    return;
                }

                if (_resources.UserData.Exists(slotPath))
                    selectedSlot = args.Slot;
            }

            if (selectedSlot == null)
            {
                selectedSlot = FindRecallSlot(owner, vessel.ID, ownedSlots);
                if (selectedSlot == null)
                {
                    if (FindDeployedSlot(owner, vessel.ID, ownedSlots) is not { } deployedSlot)
                    {
                        UpdateUi(console, actor);
                        return;
                    }

                    ReturnDeployed(ent, actor, vessel, Slot(owner, vessel.ID, deployedSlot));
                    return;
                }
            }

            if (!CanRecallStored(ent.Comp, vessel))
            {
                Deny(ent, actor, Loc.GetString(vessel.Group == VesselGroup.Expedition
                    ? "shipyard-console-no-dock"
                    : "shipyard-console-not-offered"));
                return;
            }
        }
        else
        {
            if (ownedSlots is { Count: > 0 })
            {
                Deny(ent, actor, Loc.GetString("shipyard-console-already-owned"));
                return;
            }

            if (CountOwnedInFaction(ownedAll, GetFaction(vessel.Group)) >= GetSlotLimit(owner))
            {
                Deny(ent, actor, Loc.GetString("shipyard-console-slot-limit"));
                return;
            }

            selectedSlot = 0;
        }

        var path = Slot(owner, vessel.ID, selectedSlot.Value);
        if (ListedShips.Contains(path))
        {
            Deny(ent, actor, Loc.GetString("ship-market-listed-lock"));
            return;
        }
        if (_deployed.ContainsKey(path) || recall != _resources.UserData.Exists(path))
        {
            UpdateUi(console, actor);
            return;
        }

        bool Deliver()
        {
            if (!canDeliver() || Trading.Contains(owner) || ListedShips.Contains(path) ||
                (!recall && TradeDestination(owner, vessel.ID) == null) ||
                _deployed.ContainsKey(path) || recall != _resources.UserData.Exists(path) ||
                !TryComp<ShipyardConsoleComponent>(console, out var current) ||
                !(recall ? CanRecallStored(current, vessel) : IsOffered(current, vessel)) ||
                TryComp<AccessReaderComponent>(console, out var reader) && !_access.IsAllowed(actor, console, reader))
                return false;

            if (!Launch(ent, actor, vessel, path, recall))
                return false;

            _popup.PopupCursor(Loc.GetString(recall ? "shipyard-console-recalled" : "shipyard-console-purchased",
                ("vessel", LocalizedVesselName(vessel))), actor);
            _audio.PlayPvs(ent.Comp.ConfirmSound, console);
            UpdateUi(console, actor);
            return true;
        }

        if (recall)
            Deliver();
        else
            pay(price, Deliver);
    }

    private readonly record struct OwnedShip(
        ResPath Path, bool Deployed, EntityUid Ship, VesselPrototype Proto, double Damage,
        ShipyardShopSystem.Offer Offer);

    private OwnedShip? FindOwned(Guid owner, ProtoId<VesselPrototype> vesselId, int slot)
    {
        if (!_proto.TryIndex(vesselId, out var vessel))
            return null;

        var path = Slot(owner, vesselId.Id, slot);
        if (_deployed.TryGetValue(path, out var ship) && Exists(ship) && !TerminatingOrDeleted(ship))
            return new OwnedShip(path, true, ship, vessel, GetLiveDamage(ship, vessel), GetLiveOffer(ship, vessel.Category));

        if (!_resources.UserData.Exists(path))
            return null;

        var root = ShipyardShopSystem.ReadSnapshot(_resources, path, _sawmill);
        if (root == null)
            return null;

        return new OwnedShip(path, false, EntityUid.Invalid, vessel,
            ShipyardShopSystem.GetStoredDamage(root, _proto), ShipyardShopSystem.Quote(root, vessel.Category));
    }

    private bool IsOwnedRepairBlocked(OwnedShip owned)
    {
        if (owned.Deployed)
            return IsRepairBlocked(owned.Ship, owned.Proto);

        var root = ShipyardShopSystem.ReadSnapshot(_resources, owned.Path, _sawmill);
        return root != null && IsRepairBlocked(root, owned.Proto);
    }

    private bool TryGetActionContext(Entity<ShipyardConsoleComponent> ent, EntityUid actor, ProtoId<VesselPrototype> vessel, int slot, out Guid owner)
    {
        owner = default;
        if (_ended || actor is not { Valid: true } || !_payroll.CanUseShipyard(actor, ent.Owner, out owner))
            return false;

        if (ListedShips.Contains(Slot(owner, vessel.Id, slot)))
        {
            Deny(ent.Owner, actor, Loc.GetString("ship-market-listed-lock"));
            return false;
        }

        if (TryComp<AccessReaderComponent>(ent.Owner, out var reader) && !_access.IsAllowed(actor, ent.Owner, reader))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-access-denied"));
            return false;
        }

        return true;
    }

    private async Task RefundAsync(Guid owner, bool telecrystals, int amount)
    {
        if (amount <= 0)
            return;

        try
        {
            if (await _db.ChangePayrollBalance(owner, telecrystals, amount) == null)
                throw new InvalidOperationException("Wallet rejected refund.");
        }
        catch (Exception e)
        {
            _sawmill.Error($"Shipyard refund of {amount} failed for {owner}: {e}");
        }
    }

    private static string InsufficientKey(bool telecrystals) =>
        telecrystals ? "shipyard-console-insufficient-tc" : "shipyard-console-insufficient-credits";

    private void OnSellMessage(Entity<ShipyardConsoleComponent> ent, ref ShipyardConsoleSellMessage args) =>
        _ = SellAsync(ent, args.Actor, args.Vessel, args.Slot, args.QuotedPrice);

    private async Task SellAsync(Entity<ShipyardConsoleComponent> ent, EntityUid actor,
        ProtoId<VesselPrototype> vessel, int slot, int quotedPrice)
    {
        if (!TryGetActionContext(ent, actor, vessel, slot, out var owner))
            return;

        var console = ent.Owner;
        var telecrystals = ent.Comp.Telecrystals;
        if (Trading.Contains(owner) || !_modifying.Add(owner))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-busy"));
            return;
        }

        var credited = 0;
        try
        {
            if (FindOwned(owner, vessel, slot) is not { } owned)
            {
                Deny(console, actor, Loc.GetString("shipyard-console-not-owned"));
                return;
            }

            if (!CanManage(ent.Comp, owned.Proto))
            {
                Deny(console, actor, Loc.GetString("shipyard-console-not-offered"));
                return;
            }

            var price = ShipyardShopSystem.GetSellPrice(owned.Proto, owned.Offer, telecrystals);
            if (price <= 0 || quotedPrice != price)
            {
                Deny(console, actor, Loc.GetString("shipyard-console-stale"));
                return;
            }

            if (await _db.ChangePayrollBalance(owner, telecrystals, price) == null)
            {
                Deny(console, actor, Loc.GetString(InsufficientKey(telecrystals), ("amount", price)));
                return;
            }
            credited = price;

            if (FindOwned(owner, vessel, slot) is not { } current || current.Path != owned.Path ||
                ShipyardShopSystem.GetSellPrice(current.Proto, current.Offer, telecrystals) != price)
            {
                await RefundAsync(owner, telecrystals, price);
                credited = 0;
                Deny(console, actor, Loc.GetString("shipyard-console-stale"));
                return;
            }

            var removed = current.Deployed
                ? TryRemoveDeployedShip(current.Ship, current.Path)
                : TryDeleteStoredShip(current.Path);
            if (!removed)
            {
                await RefundAsync(owner, telecrystals, price);
                credited = 0;
                Deny(console, actor, Loc.GetString("shipyard-console-sell-failed"));
                return;
            }

            credited = 0;
            _popup.PopupCursor(Loc.GetString(telecrystals ? "shipyard-console-sold-tc" : "shipyard-console-sold-credits",
                ("vessel", LocalizedVesselName(current.Proto)), ("amount", price)), actor);
            if (TryComp<ShipyardConsoleComponent>(console, out var comp))
                _audio.PlayPvs(comp.ConfirmSound, console);
            UpdateUi(console, actor);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Shipyard sale failed for {owner}: {e}");
            if (credited > 0)
                await RefundAsync(owner, telecrystals, credited);
            Deny(console, actor, Loc.GetString("shipyard-console-sell-failed"));
        }
        finally
        {
            _modifying.Remove(owner);
        }
    }

    private void OnRepairMessage(Entity<ShipyardConsoleComponent> ent, ref ShipyardConsoleRepairMessage args) =>
        _ = RepairAsync(ent, args.Actor, args.Vessel, args.Slot, args.QuotedCost);

    private async Task RepairAsync(Entity<ShipyardConsoleComponent> ent, EntityUid actor,
        ProtoId<VesselPrototype> vessel, int slot, int quotedCost)
    {
        if (!TryGetActionContext(ent, actor, vessel, slot, out var owner))
            return;

        var console = ent.Owner;
        var telecrystals = ent.Comp.Telecrystals;
        if (Trading.Contains(owner) || !_modifying.Add(owner))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-busy"));
            return;
        }

        if (_timing.CurTime < ent.Comp.NextRepairTime)
        {
            _modifying.Remove(owner);
            Deny(ent, actor, Loc.GetString("shipyard-console-repair-wait"));
            return;
        }

        var charged = 0;
        try
        {
            if (FindOwned(owner, vessel, slot) is not { } owned)
            {
                Deny(console, actor, Loc.GetString("shipyard-console-not-owned"));
                return;
            }

            if (!CanManage(ent.Comp, owned.Proto))
            {
                Deny(console, actor, Loc.GetString("shipyard-console-not-offered"));
                return;
            }

            if (IsOwnedRepairBlocked(owned))
            {
                Deny(console, actor, Loc.GetString("shipyard-console-repair-too-damaged",
                    ("vessel", LocalizedVesselName(owned.Proto))));
                return;
            }

            if (owned.Damage <= 0)
            {
                Deny(console, actor, Loc.GetString("shipyard-shop-already-repaired",
                    ("vessel", LocalizedVesselName(owned.Proto))));
                return;
            }

            var cost = ShipyardShopSystem.ToConsoleCost(ShipyardShopSystem.GetRepairCost(owned.Damage), telecrystals);
            if (cost <= 0 || quotedCost != cost)
            {
                Deny(console, actor, Loc.GetString("shipyard-console-stale"));
                return;
            }

            if (await _db.ChangePayrollBalance(owner, telecrystals, -cost) == null)
            {
                Deny(console, actor, Loc.GetString(InsufficientKey(telecrystals), ("amount", cost)));
                return;
            }
            charged = cost;

            if (FindOwned(owner, vessel, slot) is not { } current || current.Path != owned.Path ||
                ShipyardShopSystem.ToConsoleCost(ShipyardShopSystem.GetRepairCost(current.Damage), telecrystals) != cost)
            {
                await RefundAsync(owner, telecrystals, cost);
                charged = 0;
                Deny(console, actor, Loc.GetString("shipyard-console-stale"));
                return;
            }

            if (IsOwnedRepairBlocked(current))
            {
                await RefundAsync(owner, telecrystals, cost);
                charged = 0;
                Deny(console, actor, Loc.GetString("shipyard-console-repair-too-damaged",
                    ("vessel", LocalizedVesselName(current.Proto))));
                return;
            }

            ent.Comp.NextRepairTime = _timing.CurTime + ent.Comp.RepairCooldown;
            var repaired = current.Deployed
                ? TryRepairDeployed(current.Ship, current.Proto)
                : TryRepairStored(current.Path, current.Proto);
            if (!repaired)
            {
                await RefundAsync(owner, telecrystals, cost);
                charged = 0;
                Deny(console, actor, Loc.GetString("shipyard-console-repair-failed"));
                return;
            }

            charged = 0;
            _popup.PopupCursor(Loc.GetString("shipyard-shop-repaired",
                ("vessel", LocalizedVesselName(current.Proto))), actor);
            if (TryComp<ShipyardConsoleComponent>(console, out var comp))
                _audio.PlayPvs(comp.ConfirmSound, console);
            UpdateUi(console, actor);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Shipyard repair failed for {owner}: {e}");
            if (charged > 0)
            {
                await RefundAsync(owner, telecrystals, charged);
                charged = 0;
            }
            Deny(console, actor, Loc.GetString("shipyard-shop-error"));
        }
        finally
        {
            _modifying.Remove(owner);
        }
    }

    private void OnUpgradeMessage(Entity<ShipyardConsoleComponent> ent, ref ShipyardConsoleUpgradeMessage args) =>
        _ = UpgradeAsync(ent, args.Actor, args.Vessel, args.Slot, args.Kind, args.TargetTier, args.QuotedCost);

    private async Task UpgradeAsync(Entity<ShipyardConsoleComponent> ent, EntityUid actor,
        ProtoId<VesselPrototype> vessel, int slot, ShipyardUpgrade kind, int targetTier, int quotedCost)
    {
        if (!TryGetActionContext(ent, actor, vessel, slot, out var owner))
            return;

        var console = ent.Owner;
        var telecrystals = ent.Comp.Telecrystals;
        if (Trading.Contains(owner) || !_modifying.Add(owner))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-busy"));
            return;
        }

        var charged = 0;
        try
        {
            if (FindOwned(owner, vessel, slot) is not { } owned)
            {
                Deny(console, actor, Loc.GetString("shipyard-console-not-owned"));
                return;
            }

            if (!CanManage(ent.Comp, owned.Proto))
            {
                Deny(console, actor, Loc.GetString("shipyard-console-not-offered"));
                return;
            }

            if (!TryQuoteUpgrade(owned.Offer, kind, targetTier, telecrystals, out var cost) || cost <= 0 ||
                quotedCost != cost)
            {
                Deny(console, actor, Loc.GetString("shipyard-console-stale"));
                return;
            }

            if (await _db.ChangePayrollBalance(owner, telecrystals, -cost) == null)
            {
                Deny(console, actor, Loc.GetString(InsufficientKey(telecrystals), ("amount", cost)));
                return;
            }
            charged = cost;

            if (FindOwned(owner, vessel, slot) is not { } current || current.Path != owned.Path ||
                !TryQuoteUpgrade(current.Offer, kind, targetTier, telecrystals, out var currentCost) ||
                currentCost != cost)
            {
                await RefundAsync(owner, telecrystals, cost);
                charged = 0;
                Deny(console, actor, Loc.GetString("shipyard-console-stale"));
                return;
            }

            var applied = current.Deployed
                ? TryUpgradeDeployed(console, current.Ship, current.Proto, kind, targetTier)
                : TryUpgradeStored(current.Path, current.Offer, kind, targetTier);
            if (!applied)
            {
                await RefundAsync(owner, telecrystals, cost);
                charged = 0;
                Deny(console, actor, Loc.GetString("shipyard-console-upgrade-failed"));
                return;
            }

            charged = 0;
            _popup.PopupCursor(Loc.GetString("shipyard-upgrade-success"), actor);
            if (TryComp<ShipyardConsoleComponent>(console, out var comp))
                _audio.PlayPvs(comp.ConfirmSound, console);
            UpdateUi(console, actor);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Shipyard upgrade failed for {owner}: {e}");
            if (charged > 0)
            {
                await RefundAsync(owner, telecrystals, charged);
                charged = 0;
            }
            Deny(console, actor, Loc.GetString("shipyard-console-upgrade-failed"));
        }
        finally
        {
            _modifying.Remove(owner);
        }
    }

    private static int GetUpgradeCredits(ShipyardShopSystem.Offer offer, ShipyardUpgrade kind, int targetTier)
    {
        return kind switch
        {
            ShipyardUpgrade.Shield when targetTier == offer.ShieldTier && offer.ShieldCost > 0 => offer.ShieldCost,
            ShipyardUpgrade.Engines when targetTier == offer.EngineTier + 1 && offer.EngineCost > 0 => offer.EngineCost,
            ShipyardUpgrade.Armament when targetTier == offer.ArmamentTier + 1 && offer.ArmamentCost > 0 => offer.ArmamentCost,
            _ => 0,
        };
    }

    private static bool TryQuoteUpgrade(ShipyardShopSystem.Offer offer, ShipyardUpgrade kind, int targetTier,
        bool telecrystals, out int consoleCost)
    {
        consoleCost = ShipyardShopSystem.ToConsoleCost(GetUpgradeCredits(offer, kind, targetTier), telecrystals);
        return consoleCost > 0;
    }

    private bool TryUpgradeStored(ResPath path, ShipyardShopSystem.Offer offer, ShipyardUpgrade kind, int targetTier)
    {
        var credits = GetUpgradeCredits(offer, kind, targetTier);
        if (credits <= 0)
            return false;

        var root = ShipyardShopSystem.ReadSnapshot(_resources, path, _sawmill);
        if (root == null ||
            !ShipyardShopSystem.ApplyUpgrade(root, offer, kind, targetTier, credits, out var applied) ||
            applied != credits)
            return false;

        return ShipyardShopSystem.SaveSnapshot(_resources, path, root, _sawmill);
    }

    private bool TryUpgradeDeployed(EntityUid console, EntityUid ship, VesselPrototype vessel, ShipyardUpgrade kind,
        int targetTier)
    {
        if (TerminatingOrDeleted(ship))
            return false;

        TagHostileHull(ship, vessel);

        switch (kind)
        {
            case ShipyardUpgrade.Shield:
                var shield = EnsureComp<SectorDeflectorComponent>(ship);
                shield.ShuttleTier = targetTier;
                var consoleGrid = Transform(console).GridUid;
                if (consoleGrid is { } grid && TryComp<SectorDeflectorComponent>(grid, out var home))
                {
                    shield.Typan = vessel.Group == VesselGroup.Syndicate || home.Typan;
                    shield.Pirate = vessel.Group == VesselGroup.BlackMarket || home.Pirate;
                }
                else
                {
                    shield.Typan = vessel.Group == VesselGroup.Syndicate;
                    shield.Pirate = vessel.Group == VesselGroup.BlackMarket;
                }
                return true;
            case ShipyardUpgrade.Engines:
                var drive = EnsureComp<ShipyardDriveComponent>(ship);
                drive.Tier = targetTier;
                _thrusters.ApplyDriveStats(ship, drive);
                _thrusters.RefreshEngineTier(ship);
                return true;
            case ShipyardUpgrade.Armament:
                if (_turretTiers.UpgradeGrid(ship, targetTier) <= 0)
                    return false;
                EnsureComp<ShipyardArmamentTierComponent>(ship).Tier =
                    Math.Clamp(targetTier, 1, ShuttleTurretTiers.MaxTier);
                return true;
            default:
                return false;
        }
    }

    // Marks BlackMarket and Syndicate vessels as hostile for the green-zone BSA system.
    private void TagHostileHull(EntityUid ship, VesselPrototype vessel)
    {
        var pirate = vessel.Group == VesselGroup.BlackMarket;
        var typan = vessel.Group == VesselGroup.Syndicate;
        if (!pirate && !typan)
        {
            RemComp<SectorHostileShuttleComponent>(ship);
            return;
        }

        var hostile = EnsureComp<SectorHostileShuttleComponent>(ship);
        hostile.Pirate = pirate;
        hostile.Typan = typan;
    }

    internal bool TryRepairDeployed(EntityUid ship, VesselPrototype vessel)
    {
        var total = GetBlueprintTotalParts(vessel);
        var missing = CountMissingParts(ship, vessel);
        if (IsRepairBlockedByMissingParts(missing, total))
            return false;

        var repaired = ClearAllDamage(ship);
        if (missing > 0)
            repaired |= RestoreFromBlueprint(ship, vessel.ShuttlePath);
        repaired |= RepairLights(ship);
        repaired |= CleanShipFloor(ship);
        if (repaired)
            FillAtmosphere(ship);
        return repaired;
    }

    /// <summary>
    ///     Removes puddles, AutoCleaning-eligible trash, airlock assemblies and destroyed
    ///     wall/machine debris from a ship grid.
    /// </summary>
    private bool CleanShipFloor(EntityUid grid)
    {
        var toDelete = new List<EntityUid>();

        var puddles = EntityQueryEnumerator<PuddleComponent, TransformComponent>();
        while (puddles.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                toDelete.Add(uid);
        }

        var litter = EntityQueryEnumerator<TagComponent, TransformComponent>();
        while (litter.MoveNext(out var uid, out var tag, out var xform))
        {
            if (xform.GridUid == grid &&
                _autoCleaning.ClassifyLitter(uid, tag, xform) == AutoCleaningSystem.LitterState.Cleanable)
                toDelete.Add(uid);
        }

        var assemblies = EntityQueryEnumerator<TransformComponent>();
        while (assemblies.MoveNext(out var uid, out var xform))
        {
            if (xform.GridUid == grid && IsAirlockAssembly(uid))
                toDelete.Add(uid);
        }

        // A destroyed wall becomes a girder and a destroyed machine becomes a frame.
        // Repair rebuilds those parts from the blueprint, so the remnants are removed too.
        var debris = EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (debris.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.GridUid == grid && IsRepairDebris(meta.EntityPrototype?.ID))
                toDelete.Add(uid);
        }

        var cleaned = false;
        foreach (var uid in toDelete)
        {
            if (TerminatingOrDeleted(uid))
                continue;
            Del(uid);
            cleaned = true;
        }
        return cleaned;
    }

    /// <summary>
    ///     Replaces broken or missing light bulbs and refreshes fixture lighting.
    /// </summary>
    private bool RepairLights(EntityUid grid)
    {
        var repaired = false;

        // Fix persisted bulbs by their fixture parent instead of relying on the container slot being wired.
        var bulbs = EntityQueryEnumerator<LightBulbComponent, TransformComponent>();
        while (bulbs.MoveNext(out var bulbUid, out var bulbComp, out var bulbXform))
        {
            if (bulbComp.State == LightBulbState.Normal)
                continue;

            var fixture = bulbXform.ParentUid;
            if (!TryComp<PoweredLightComponent>(fixture, out var light) ||
                !TryComp<TransformComponent>(fixture, out var fixtureXform) ||
                fixtureXform.GridUid != grid || !fixtureXform.Anchored)
                continue;

            _lightBulbs.SetState(bulbUid, LightBulbState.Normal, bulbComp);
            _poweredLight.SetState(fixture, light.On, light);
            repaired = true;
        }

        // Replace missing bulbs so empty or ejected fixtures work again after a repair.
        var lights = EntityQueryEnumerator<PoweredLightComponent, TransformComponent>();
        while (lights.MoveNext(out var uid, out var light, out var xform))
        {
            if (xform.GridUid != grid || !xform.Anchored || light.HasLampOnSpawn is not { } bulbProto)
                continue;

            _containers.TryGetContainer(uid, SharedPoweredLightSystem.LightBulbContainer, out var container);
            var bulbUid = _poweredLight.GetBulb(uid, light) ?? container?.ContainedEntities.FirstOrDefault();
            if (bulbUid is not null)
                continue;

            var spawned = Spawn(bulbProto.Id, Transform(uid).Coordinates);
            if (container != null ? !_containers.Insert(spawned, container) : !_poweredLight.InsertBulb(uid, spawned, light))
            {
                Del(spawned);
                continue;
            }

            _poweredLight.SetState(uid, light.On, light);
            repaired = true;
        }

        return repaired;
    }

    private int CountLampIssues(EntityUid grid)
    {
        var count = 0;
        var lights = EntityQueryEnumerator<PoweredLightComponent, TransformComponent>();
        while (lights.MoveNext(out var uid, out var light, out var xform))
        {
            if (xform.GridUid != grid || !xform.Anchored)
                continue;

            var bulbUid = _poweredLight.GetBulb(uid, light);
            if (bulbUid is { } bulb)
            {
                if (TryComp<LightBulbComponent>(bulb, out var bulbComp) && bulbComp.State != LightBulbState.Normal)
                    count++;
            }
            else if (light.HasLampOnSpawn != null)
            {
                count++;
            }
        }
        return count;
    }

    private int CountLiveMess(EntityUid grid)
    {
        var count = 0;
        var puddles = EntityQueryEnumerator<PuddleComponent, TransformComponent>();
        while (puddles.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid)
                count++;
        }

        var litter = EntityQueryEnumerator<TagComponent, TransformComponent>();
        while (litter.MoveNext(out var uid, out var tag, out var xform))
        {
            if (xform.GridUid == grid &&
                _autoCleaning.ClassifyLitter(uid, tag, xform) == AutoCleaningSystem.LitterState.Cleanable)
                count++;
        }

        var assemblies = EntityQueryEnumerator<TransformComponent>();
        while (assemblies.MoveNext(out var uid, out var xform))
        {
            if (xform.GridUid == grid && IsAirlockAssembly(uid))
                count++;
        }

        return count;
    }

    private bool IsAirlockAssembly(EntityUid uid) =>
        MetaData(uid).EntityPrototype?.ID.Contains("AirlockAssembly", StringComparison.Ordinal) == true;

    private void EnableShipApcs(EntityUid ship)
    {
        var query = EntityQueryEnumerator<ApcComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var apc, out var xform))
        {
            if (xform.GridUid == ship && !apc.MainBreakerEnabled)
                _apc.ApcToggleBreaker(uid, apc);
        }
    }

    private bool ClearAllDamage(EntityUid ship)
    {
        var repaired = false;
        if (TryComp<DamageableComponent>(ship, out var rootDamageable) && rootDamageable.TotalDamage > 0)
        {
            _damage.SetAllDamage((ship, rootDamageable), 0);
            repaired = true;
        }

        ForEachSavedDescendant(ship, uid =>
        {
            if (!TryComp<DamageableComponent>(uid, out var damageable) || damageable.TotalDamage <= 0)
                return;

            _damage.SetAllDamage((uid, damageable), 0);
            repaired = true;
        });
        return repaired;
    }

    internal bool TryRepairStored(ResPath path, VesselPrototype vessel)
    {
        if (!_resources.ContentFileExists(vessel.ShuttlePath))
            return ShipyardShopSystem.TryRepairSnapshot(_resources, path, _sawmill);
        if (!_resources.UserData.TryReadAllText(path, out var saved))
            return false;

        _map.CreateMap(out var tempMap);
        try
        {
            using var reader = new StringReader(SanitizeStoredShipForLoad(path, saved));
            if (!_mapLoader.TryLoadGrid(tempMap, reader, path.ToString(), out var loaded) || loaded is not { } loadedGrid)
            {
                _sawmill.Warning($"Could not load stored ship {path} for repair");
                return false;
            }

            var grid = loadedGrid.Owner;
            if (IsRepairBlocked(grid, vessel))
                return false;

            ClearAllDamage(grid);
            RestoreFromBlueprint(grid, vessel.ShuttlePath);
            RepairLights(grid);
            CleanShipFloor(grid);
            var remainingParts = CountMissingParts(grid, vessel);
            if (remainingParts > 0)
            {
                _sawmill.Warning($"Repair of stored ship {path} left {remainingParts} missing blueprint parts");
                var snapshot = EnsureComp<StoredShipDamageComponent>(grid);
                snapshot.Damage.Clear();
                snapshot.MissingParts = remainingParts;
                snapshot.StructuralDamage = remainingParts * ShipyardShopSystem.StructuralDamagePerPart;
            }
            else
            {
                RemComp<StoredShipDamageComponent>(grid);
            }

            FillAtmosphere(grid);

            using var writer = new StringWriter();
            if (!TrySaveGridForPersistence(grid, writer))
                return false;

            using var yaml = new StringReader(writer.ToString());
            if (DataNodeParser.ParseYamlStream(yaml).FirstOrDefault()?.Root is not MappingDataNode root)
                return false;

            return ShipyardShopSystem.SaveSnapshot(_resources, path, root, _sawmill);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to repair stored ship {path}: {e}");
            return false;
        }
        finally
        {
            if (_map.MapExists(tempMap))
                _map.DeleteMap(tempMap);
        }
    }

    private BlueprintInfo? GetBlueprintInfo(VesselPrototype vessel)
    {
        if (_blueprints.TryGetValue(vessel.ShuttlePath, out var cached))
            return cached;

        BlueprintInfo? info = null;
        if (_resources.ContentFileExists(vessel.ShuttlePath))
        {
            _map.CreateMap(out var tempMap);
            try
            {
                if (_mapLoader.TryLoadGrid(tempMap, vessel.ShuttlePath, out var grid) && grid is { } loadedGrid)
                    info = CaptureBlueprint(loadedGrid.Owner, loadedGrid.Comp);
            }
            catch (Exception e)
            {
                _sawmill.Warning($"Failed to read blueprint {vessel.ShuttlePath}: {e}");
            }
            finally
            {
                if (_map.MapExists(tempMap))
                    _map.DeleteMap(tempMap);
            }
        }

        _blueprints[vessel.ShuttlePath] = info;
        return info;
    }

    private BlueprintInfo CaptureBlueprint(EntityUid gridUid, MapGridComponent grid)
    {
        var info = new BlueprintInfo();
        foreach (var tileRef in _map.GetAllTiles(gridUid, grid))
        {
            if (!tileRef.Tile.IsEmpty)
                info.Tiles[tileRef.GridIndices] = tileRef.Tile;
        }
        info.AnchoredParts = CollectBlueprintParts(gridUid);
        info.TotalParts = info.Tiles.Count + info.AnchoredParts.Values.Sum();
        info.HullHp = GetBlueprintHullHp(gridUid);
        return info;
    }

    private double GetBlueprintHullHp(EntityUid gridUid)
    {
        var total = 0.0;
        ForEachSavedDescendant(gridUid, uid => total += GetDestroyedAt(uid));
        return total;
    }

    private double GetDestroyedAt(EntityUid uid)
    {
        if (!HasComp<DamageableComponent>(uid) || !TryComp<DestructibleComponent>(uid, out var destructible))
            return 0;

        var destroyedAt = _destructible.DestroyedAt(uid, destructible);
        return destroyedAt == FixedPoint2.MaxValue ? 0 : destroyedAt.Float();
    }

    private int CountMissingParts(EntityUid ship, VesselPrototype vessel)
    {
        if (GetBlueprintInfo(vessel) is not { } blueprint || !TryComp<MapGridComponent>(ship, out var grid))
            return 0;

        var missing = 0;
        foreach (var (indices, original) in blueprint.Tiles)
        {
            if (!_map.TryGetTile(grid, indices, out var current))
                current = default;
            if (IsDestroyedTile(original, current))
                missing++;
        }

        var present = CollectBlueprintParts(ship);
        foreach (var (key, count) in blueprint.AnchoredParts)
            missing += Math.Max(0, count - present.GetValueOrDefault(key));
        return missing;
    }

    internal bool IsRepairBlocked(EntityUid ship, VesselPrototype vessel)
    {
        var total = GetBlueprintTotalParts(vessel);
        return IsRepairBlockedByMissingParts(CountMissingParts(ship, vessel), total);
    }

    internal bool IsRepairBlocked(MappingDataNode root, VesselPrototype vessel)
    {
        var total = GetBlueprintTotalParts(vessel);
        return IsRepairBlockedByMissingParts(ShipyardShopSystem.GetStoredMissingParts(root), total);
    }

    /// <summary>Shuttles missing more than 40% of hull and structure cannot be repaired.</summary>
    internal static bool IsRepairBlockedByMissingParts(int missing, int total) => total > 0 && missing * 5 > total * 2;

    private int GetBlueprintTotalParts(VesselPrototype vessel) =>
        GetBlueprintInfo(vessel)?.TotalParts ?? 0;

    private bool IsDestroyedTile(Tile original, Tile current)
    {
        if (original.IsEmpty || original.TypeId == current.TypeId)
            return false;
        if (current.IsEmpty)
            return true;
        if (!_tileDefs.TryGetDefinition(current.TypeId, out var currentDef))
            return false;
        return currentDef.ID is "Space" or "Lattice" or "Plating";
    }

    private Dictionary<(Vector2i Tile, string Prototype), int> CollectBlueprintParts(EntityUid grid)
    {
        var parts = new Dictionary<(Vector2i, string), int>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (TerminatingOrDeleted(child) || !TryComp<TransformComponent>(child, out var xform))
                continue;
            if (!xform.Anchored && !HasComp<AnchorableComponent>(child))
                continue;

            var prototype = MetaData(child).EntityPrototype?.ID;
            if (string.IsNullOrEmpty(prototype) || IsRepairDebris(prototype))
                continue;

            var key = (TileIndex(xform.LocalPosition), prototype);
            parts[key] = parts.GetValueOrDefault(key) + 1;
        }
        return parts;
    }

    private bool RestoreFromBlueprint(EntityUid target, ResPath blueprintPath)
    {
        if (!_resources.ContentFileExists(blueprintPath) || !TryComp<MapGridComponent>(target, out var targetGrid))
            return false;

        // Restoring hull tiles on a damaged grid must not split it into off-grid pieces mid-repair.
        var canSplit = targetGrid.CanSplit;
        targetGrid.CanSplit = false;

        _map.CreateMap(out var tempMap);
        try
        {
            if (!_mapLoader.TryLoadGrid(tempMap, blueprintPath, out var blueprint) || blueprint is not { } blueprintGrid)
                return false;

            var restored = false;
            var turretTier = GetGridArmamentTier(target);
            foreach (var tileRef in _map.GetAllTiles(blueprintGrid.Owner, blueprintGrid.Comp))
            {
                var original = tileRef.Tile;
                if (original.IsEmpty)
                    continue;
                if (!_map.TryGetTile(targetGrid, tileRef.GridIndices, out var current))
                    current = default;
                if (!IsDestroyedTile(original, current))
                    continue;

                _map.SetTile(target, targetGrid, tileRef.GridIndices, original);
                restored = true;
            }

            var liveByKey = new Dictionary<(Vector2i Tile, string Prototype, Direction Rotation), Queue<EntityUid>>();
            var liveChildren = Transform(target).ChildEnumerator;
            while (liveChildren.MoveNext(out var liveChild))
            {
                if (TerminatingOrDeleted(liveChild) ||
                    !TryComp<TransformComponent>(liveChild, out var liveXform) ||
                    !liveXform.Anchored && !HasComp<AnchorableComponent>(liveChild))
                    continue;

                var livePrototype = MetaData(liveChild).EntityPrototype?.ID;
                if (string.IsNullOrEmpty(livePrototype))
                    continue;

                var liveKey = (TileIndex(liveXform.LocalPosition), livePrototype, liveXform.LocalRotation.GetDir());
                if (!liveByKey.TryGetValue(liveKey, out var liveQueue))
                    liveByKey[liveKey] = liveQueue = new Queue<EntityUid>();
                liveQueue.Enqueue(liveChild);
            }

            var templateToLive = new Dictionary<EntityUid, EntityUid>();
            var spawnedParts = new HashSet<EntityUid>();
            var blueprintChildren = new List<(EntityUid Child, TransformComponent Xform)>();
            var children = Transform(blueprintGrid.Owner).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (TerminatingOrDeleted(child) || !TryComp<TransformComponent>(child, out var xform))
                    continue;
                if (!xform.Anchored && !HasComp<AnchorableComponent>(child))
                    continue;

                var prototype = MetaData(child).EntityPrototype?.ID;
                if (string.IsNullOrEmpty(prototype) || IsRepairDebris(prototype))
                    continue;

                var key = (TileIndex(xform.LocalPosition), prototype, xform.LocalRotation.GetDir());
                blueprintChildren.Add((child, xform));
                if (liveByKey.TryGetValue(key, out var liveQueue) && liveQueue.TryDequeue(out var liveChild))
                {
                    templateToLive[child] = liveChild;
                    continue;
                }

                var spawned = Spawn(prototype, new EntityCoordinates(target, xform.LocalPosition));
                var spawnedXform = Transform(spawned);
                _transform.SetLocalRotation(spawned, xform.LocalRotation, spawnedXform);
                if (xform.Anchored && !spawnedXform.Anchored)
                    _transform.AnchorEntity(spawned, spawnedXform);
                if (turretTier > 1 && HasComp<ShuttleTurretComponent>(spawned))
                    _turretTiers.SetTurretTier(spawned, turretTier);
                templateToLive[child] = spawned;
                spawnedParts.Add(spawned);
                restored = true;
            }

            if (spawnedParts.Count > 0)
                RestoreBlueprintOverrides(blueprintChildren, templateToLive, spawnedParts);
            return restored;
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to restore blueprint {blueprintPath} on {target}: {e}");
            return false;
        }
        finally
        {
            if (_map.MapExists(tempMap))
                _map.DeleteMap(tempMap);
            if (TryComp<MapGridComponent>(target, out var restoredGrid))
                restoredGrid.CanSplit = canSplit;
        }
    }

    private int GetGridArmamentTier(EntityUid grid)
    {
        var tier = 1;
        if (TryComp<ShipyardArmamentTierComponent>(grid, out var stored))
            tier = Math.Clamp(stored.Tier, 1, ShuttleTurretTiers.MaxTier);

        var turrets = EntityQueryEnumerator<ShuttleTurretComponent, ShuttleTurretTierComponent, TransformComponent>();
        while (turrets.MoveNext(out _, out _, out var turretTier, out var xform))
        {
            if (xform.GridUid != grid || !xform.Anchored)
                continue;
            tier = Math.Max(tier, Math.Clamp(turretTier.Tier, 1, ShuttleTurretTiers.MaxTier));
        }

        return tier;
    }

    private void RestoreBlueprintOverrides(
        List<(EntityUid Child, TransformComponent Xform)> blueprintChildren,
        Dictionary<EntityUid, EntityUid> templateToLive,
        HashSet<EntityUid> spawnedParts)
    {
        foreach (var (templateChild, xform) in blueprintChildren)
        {
            if (!templateToLive.TryGetValue(templateChild, out var liveChild) || TerminatingOrDeleted(liveChild))
                continue;

            if (spawnedParts.Contains(liveChild) &&
                TryComp<AtmosPipeColorComponent>(templateChild, out var templateColor))
            {
                var liveColor = EnsureComp<AtmosPipeColorComponent>(liveChild);
                _pipeColors.SetColor(liveChild, liveColor, templateColor.Color);
            }

            if (TryComp<DeviceListComponent>(templateChild, out var templateList))
            {
                var liveList = EnsureComp<DeviceListComponent>(liveChild);
                // Map-loaded device lists do not always restore the reverse links on devices.
                foreach (var existingDevice in liveList.Devices)
                {
                    if (!TerminatingOrDeleted(existingDevice) &&
                        TryComp<DeviceNetworkComponent>(existingDevice, out var existingNetwork))
                        existingNetwork.DeviceLists.Add(liveChild);
                }

                var mappedDevices = new List<EntityUid>();
                foreach (var templateDevice in templateList.Devices)
                {
                    if (templateToLive.TryGetValue(templateDevice, out var mapped) && Exists(mapped))
                        mappedDevices.Add(mapped);
                }

                if (mappedDevices.Count > 0)
                    _deviceLists.UpdateDeviceList(liveChild, mappedDevices, merge: true, deviceList: liveList);
            }

            if (!TryComp<DeviceLinkSourceComponent>(templateChild, out var templateSource) ||
                !TryComp<DeviceLinkSourceComponent>(liveChild, out var liveSource))
                continue;

            foreach (var (templateSink, ports) in templateSource.LinkedPorts)
            {
                if (!templateToLive.TryGetValue(templateSink, out var liveSink) || TerminatingOrDeleted(liveSink))
                    continue;

                var mappedPorts = ports.Select(p => (p.Source.Id, p.Sink.Id)).ToList();
                if (mappedPorts.Count > 0)
                    _deviceLinks.SaveLinks(null, liveChild, liveSink, mappedPorts, liveSource);
            }
        }
    }

    private static Vector2i TileIndex(Vector2 localPosition) =>
        new((int) MathF.Floor(localPosition.X), (int) MathF.Floor(localPosition.Y));

    private bool TryDeleteStoredShip(ResPath path)
    {
        try
        {
            if (_resources.UserData.Exists(path))
                _resources.UserData.Delete(path);
            return true;
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to delete stored ship {path}: {e}");
            return false;
        }
    }

    private bool TryRemoveDeployedShip(EntityUid ship, ResPath path)
    {
        try
        {
            EvacuateCrew(ship);
            if (_resources.UserData.Exists(path))
                _resources.UserData.Delete(path);
            _deployed.Remove(path);
            ForgetShuttleNumber(ship);
            QueueDel(ship);
            return true;
        }
        catch (Exception e)
        {
            RestoreEvacuatedCrew(ship);
            _sawmill.Error($"Failed to sell deployed ship {ship} at {path}: {e}");
            return false;
        }
    }

    private void EvacuateCrew(EntityUid ship)
    {
        var crew = new List<EntityUid>();
        var query = EntityQueryEnumerator<TransformComponent>();
        while (query.MoveNext(out var uid, out var xform))
        {
            if (xform.GridUid != ship || TerminatingOrDeleted(uid))
                continue;
            if (!HasComp<ActorComponent>(uid) && !HasComp<MindContainerComponent>(uid))
                continue;
            crew.Add(uid);
        }

        var shipXform = Transform(ship);
        var shipWorldRot = _transform.GetWorldRotation(shipXform);
        var shipInvWorldMatrix = _transform.GetInvWorldMatrix(shipXform);
        var moved = _evacuatedCrew.GetValueOrDefault(ship);
        foreach (var uid in crew)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<TransformComponent>(uid, out var xform))
                continue;

            // Remember the original pose so the crew keep their world position and a failed sale can put them back.
            var worldPos = _transform.GetWorldPosition(xform);
            var localPos = Vector2.Transform(worldPos, shipInvWorldMatrix);
            var localRot = _transform.GetWorldRotation(xform) - shipWorldRot;

            _containers.TryRemoveFromContainer(uid, true);
            _buckle.Unbuckle(uid, null);

            if (!TryComp<TransformComponent>(uid, out xform))
                continue;

            var mapUid = xform.MapUid ?? shipXform.MapUid;
            if (mapUid is not { } map || TerminatingOrDeleted(map))
                continue;

            // Leave the crew at their current world position and rotation instead of moving them to the console.
            _transform.SetCoordinates(uid, xform, new EntityCoordinates(map, worldPos));
            // A moving ship must not leave its crew drifting after the grid disappears.
            if (TryComp<PhysicsComponent>(uid, out var body))
            {
                var physics = EntityManager.System<SharedPhysicsSystem>();
                physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
                physics.SetAngularVelocity(uid, 0f, body: body);
            }
            // Keep grid traversal from reattaching crew to this grid before its queued deletion flushes.
            xform.GridTraversal = false;
            moved ??= _evacuatedCrew[ship] = new List<EvacuatedCrewMember>(crew.Count);
            moved.Add(new EvacuatedCrewMember(uid, localPos, localRot));
        }
    }

    private double GetLiveDamage(EntityUid ship, VesselPrototype vessel) =>
        GetLiveDamage(ship, vessel, out _);

    private double GetLiveDamage(EntityUid ship, VesselPrototype vessel, out int damagePercent)
    {
        var total = 0.0;
        var hullLost = 0.0;
        ForEachSavedDescendant(ship, uid =>
        {
            if (TryComp<DamageableComponent>(uid, out var damageable) && damageable.TotalDamage > 0)
            {
                var amount = damageable.TotalDamage.Float();
                total += amount;
                hullLost += amount;
            }
        });

        var info = GetBlueprintInfo(vessel);
        var hullMax = info?.HullHp ?? 0;
        var missingParts = CountMissingParts(ship, vessel);
        if (missingParts > 0)
        {
            total += missingParts * ShipyardShopSystem.StructuralDamagePerPart;
            if (info is { TotalParts: > 0, HullHp: > 0 })
                hullLost += missingParts * hullMax / info.TotalParts;
        }

        total += CountLampIssues(ship) * ShipyardShopSystem.LampDamage;
        total += CountLiveMess(ship) * ShipyardShopSystem.CleanupDamagePerItem;
        damagePercent = ShipyardShopSystem.GetDamagePercent(hullLost, hullMax, total);
        return total;
    }

    internal int GetStoredDamagePercent(MappingDataNode root, VesselPrototype? vessel, double hullDamage, double rawDamage)
    {
        if (rawDamage <= 0)
            return 0;

        var info = vessel == null ? null : GetBlueprintInfo(vessel);
        var hullMax = info?.HullHp ?? 0;
        var hullLost = hullDamage;
        if (info is { TotalParts: > 0, HullHp: > 0 })
            hullLost += ShipyardShopSystem.GetStoredMissingParts(root) * hullMax / info.TotalParts;
        return ShipyardShopSystem.GetDamagePercent(hullLost, hullMax, rawDamage);
    }

    private ShipyardShopSystem.Offer GetLiveOffer(EntityUid ship, VesselSize size)
    {
        var tier = 1;
        if (TryComp<ShipyardDriveComponent>(ship, out var drive))
            tier = Math.Clamp(drive.Tier, 1, 3);

        var shieldInstalled = TryComp<SectorDeflectorComponent>(ship, out var shield) && shield.ShuttleTier > 0;
        var turretTiers = new List<int>();
        var turrets = EntityQueryEnumerator<ShuttleTurretComponent, TransformComponent>();
        while (turrets.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != ship || !xform.Anchored)
                continue;

            turretTiers.Add(TryComp<ShuttleTurretTierComponent>(uid, out var turretTier) ? turretTier.Tier : 1);
        }

        return ShipyardShopSystem.MakeOffer(size, tier, CountEngines(ship), shieldInstalled,
            ShipyardShopSystem.SummarizeArmament(turretTiers));
    }

    private int CountEngines(EntityUid ship)
    {
        var count = 0;
        var query = EntityQueryEnumerator<ThrusterComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != ship || !xform.Anchored)
                continue;
            if (MetaData(uid).EntityPrototype?.ID is "Thruster" or "SmallThruster" or "ThrusterLarge"
                or "ThrusterTier2" or "ThrusterTier3")
                count++;
        }
        return count;
    }

    private void ForEachSavedDescendant(EntityUid parent, Action<EntityUid> action)
    {
        var children = Transform(parent).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!IsSerializableForSave(child))
                continue;
            action(child);
            ForEachSavedDescendant(child, action);
        }
    }

    private bool IsSerializableForSave(EntityUid uid) =>
        !IsCrew(uid) && !IsRepairDebris(uid) && MetaData(uid).EntityPrototype?.MapSavable != false;

    private bool IsRepairDebris(EntityUid uid) =>
        IsRepairDebris(MetaData(uid).EntityPrototype?.ID);

    private static bool IsRepairDebris(string? prototype) =>
        prototype == "MachineFrameDestroyed" ||
        prototype is not null &&
        (prototype.EndsWith("Girder", StringComparison.Ordinal) ||
         prototype.EndsWith("GirderDiagonal", StringComparison.Ordinal));

    private bool IsInstalledLightBulb(EntityUid uid)
    {
        if (!TryComp<TransformComponent>(uid, out var xform) ||
            !TryComp<PoweredLightComponent>(xform.ParentUid, out var light))
            return false;

        return light.LightBulbContainer?.ContainedEntity == uid;
    }

    private bool IsPersistedEntity(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<MetaDataComponent>(uid, out var meta) ||
            meta.EntityPrototype?.MapSavable == false || IsCrew(uid) || HasComp<PuddleComponent>(uid) ||
            IsRepairDebris(meta.EntityPrototype?.ID))
            return false;

        if (!TryComp<TransformComponent>(uid, out var xform))
            return false;

        if (xform.Anchored || IsInstalledLightBulb(uid))
            return true;

        // A door board is part of the airlock/windoor, not loose cargo. Recalled snapshots skip
        // MapInit (so ContainerFill does not refill it), and without the board the door denies everyone.
        return HasComp<DoorElectronicsComponent>(uid) &&
               TryComp<AccessReaderComponent>(xform.ParentUid, out var parentReader) &&
               parentReader.ContainerAccessProvider != null;
    }

    private HashSet<EntityUid> CollectPersistedEntities(EntityUid grid)
    {
        var persisted = new HashSet<EntityUid> { grid };
        var stack = new Stack<EntityUid>();
        stack.Push(grid);
        while (stack.Count > 0)
        {
            var children = Transform(stack.Pop()).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (!IsPersistedEntity(child) || !persisted.Add(child))
                    continue;
                stack.Push(child);
            }
        }
        return persisted;
    }

    private sealed class PrunedSnapshotRefs
    {
        public List<(EntityUid Storage, EntityUid Item, ItemStorageLocation Location)> StoredItems = new();
        public List<(EntityUid Source, EntityUid Sink, HashSet<(ProtoId<SourcePortPrototype> Source, ProtoId<SinkPortPrototype> Sink)> Ports)> Links = new();
    }

#pragma warning disable RA0002 // Serializer-only pruning edits link storage exactly like SharedDeviceLinkSystem does.
    private PrunedSnapshotRefs PruneExcludedReferences(HashSet<EntityUid> persisted)
    {
        var pruned = new PrunedSnapshotRefs();
        foreach (var uid in persisted)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (TryComp<StorageComponent>(uid, out var storage) && storage.StoredItems.Count > 0)
            {
                List<EntityUid>? toRemove = null;
                foreach (var item in storage.StoredItems.Keys)
                {
                    if (!persisted.Contains(item))
                        (toRemove ??= new()).Add(item);
                }

                if (toRemove != null)
                {
                    foreach (var item in toRemove)
                    {
                        if (storage.StoredItems.Remove(item, out var location))
                            pruned.StoredItems.Add((uid, item, location));
                    }
                }
            }

            if (TryComp<DeviceLinkSourceComponent>(uid, out var source) && source.LinkedPorts.Count > 0)
            {
                List<EntityUid>? toRemove = null;
                foreach (var sink in source.LinkedPorts.Keys)
                {
                    if (!persisted.Contains(sink))
                        (toRemove ??= new()).Add(sink);
                }

                if (toRemove != null)
                {
                    foreach (var sink in toRemove)
                    {
                        if (source.LinkedPorts.Remove(sink, out var ports))
                            pruned.Links.Add((uid, sink, ports));
                    }
                }
            }
        }
        return pruned;
    }

    private void RestoreExcludedReferences(PrunedSnapshotRefs pruned)
    {
        foreach (var (storageUid, itemUid, location) in pruned.StoredItems)
        {
            if (TerminatingOrDeleted(storageUid) || TerminatingOrDeleted(itemUid) ||
                !TryComp<StorageComponent>(storageUid, out var storage) ||
                storage.StoredItems.ContainsKey(itemUid) ||
                storage.Container == null || !storage.Container.Contains(itemUid))
                continue;

            storage.StoredItems[itemUid] = location;
        }

        foreach (var (sourceUid, sinkUid, ports) in pruned.Links)
        {
            if (TerminatingOrDeleted(sourceUid) || !TryComp<DeviceLinkSourceComponent>(sourceUid, out var source))
                continue;

            if (!source.LinkedPorts.TryGetValue(sinkUid, out var sinkPorts))
                source.LinkedPorts[sinkUid] = sinkPorts = new();
            sinkPorts.UnionWith(ports);
        }
    }
#pragma warning restore RA0002

    private int NextShuttleNumber()
    {
        List<EntityUid>? stale = null;
        foreach (var uid in _shuttleNumbers.Keys)
        {
            if (!Exists(uid) || TerminatingOrDeleted(uid))
                (stale ??= new()).Add(uid);
        }

        if (stale != null)
        {
            foreach (var uid in stale)
                _shuttleNumbers.Remove(uid);
        }

        var used = new HashSet<int>();
        foreach (var info in _shuttleNumbers.Values)
            used.Add(info.Number);

        for (var i = 0; i < 900; i++)
        {
            if (_nextShuttleNumber is < 100 or > 999)
                _nextShuttleNumber = 100;
            var candidate = _nextShuttleNumber++;
            if (!used.Contains(candidate))
                return candidate;
        }

        return _nextShuttleNumber = 100;
    }

    private void AssignShuttleNumber(EntityUid ship, string baseName)
    {
        if (!TryComp<MetaDataComponent>(ship, out var metadata))
            return;

        var number = NextShuttleNumber();
        var numberedName = FormatShuttleName(baseName, number);
        _metaData.SetEntityName(ship, numberedName, metadata);
        _shuttleNumbers[ship] = new ShuttleNumberInfo(number, baseName, numberedName);
    }

    private void ForgetShuttleNumber(EntityUid ship) => _shuttleNumbers.Remove(ship);

    private bool TrySaveGridForPersistence(EntityUid grid, TextWriter writer)
    {
        var persisted = CollectPersistedEntities(grid);
        var pruned = PruneExcludedReferences(persisted);
        var restoreNumberedName = false;
        var numberedName = string.Empty;
        if (_shuttleNumbers.TryGetValue(grid, out var numberInfo) &&
            TryComp<MetaDataComponent>(grid, out var metadata) &&
            metadata.EntityName == numberInfo.NumberedName)
        {
            // The hull number is session-only: keep it out of the stored snapshot and give the
            // shuttle a fresh one whenever the snapshot is loaded again.
            numberedName = numberInfo.NumberedName;
            _metaData.SetEntityName(grid, numberInfo.BaseName, metadata, raiseEvents: false);
            restoreNumberedName = true;
        }

        _saving = grid;
        _mapLoader.OnIsSerializable += ExcludeUnpersisted;
        try
        {
            return _mapLoader.TrySaveGrid(grid, writer, new SerializationOptions
                { MissingEntityBehaviour = MissingEntityBehaviour.Ignore });
        }
        finally
        {
            _saving = null;
            _mapLoader.OnIsSerializable -= ExcludeUnpersisted;
            if (restoreNumberedName && Exists(grid) && !TerminatingOrDeleted(grid) &&
                TryComp<MetaDataComponent>(grid, out var restoredMetadata))
                _metaData.SetEntityName(grid, numberedName, restoredMetadata, raiseEvents: false);
            RestoreExcludedReferences(pruned);
        }
    }

    private bool TryGetDockTarget(EntityUid console, VesselPrototype vessel, out EntityUid station,
        out StationDataComponent? stationData, out EntityUid targetGrid)
    {
        station = default;
        stationData = null;
        targetGrid = default;

        var consoleGrid = Transform(console).GridUid;
        var owning = _station.GetOwningStation(console);
        if (owning is not { Valid: true } && consoleGrid is { } grid)
        {
            var docked = GetDockedGrid(grid) ?? grid;
            consoleGrid = docked;
            owning = _station.GetOwningStation(docked);
        }

        if (owning is { Valid: true } owningId &&
            TryComp<StationDataComponent>(owningId, out var data) &&
            _station.GetLargestGrid((owningId, data)) is { } largestGrid)
        {
            station = owningId;
            stationData = data;
            // Consoles on outpost grids (trade mall, expedition lodge) dock to their own grid;
            // consoles on the main station keep docking to the largest station grid.
            targetGrid = consoleGrid is { } anchor && anchor != largestGrid ? anchor : largestGrid;
            return true;
        }

        if (vessel.Group == VesselGroup.Expedition || consoleGrid is not { } fallback)
            return false;

        // A console on a ship outside a station docks new vessels to the ship's docked grid,
        // or next to the ship itself when it is not docked.
        targetGrid = fallback;
        return true;
    }

    private EntityUid? GetDockedGrid(EntityUid grid)
    {
        var docks = EntityQueryEnumerator<DockingComponent, TransformComponent>();
        while (docks.MoveNext(out _, out var dock, out var xform))
        {
            if (xform.GridUid != grid || dock.DockedWith is not { } other || !Exists(other))
                continue;

            if (Transform(other).GridUid is { } dockedGrid && dockedGrid != grid)
                return dockedGrid;
        }

        return null;
    }

    private bool TryStoreDeployedToHangar(ResPath path, out string? error)
    {
        error = null;
        if (!_deployed.TryGetValue(path, out var ship) || !Exists(ship) || TerminatingOrDeleted(ship))
        {
            error = Loc.GetString("shipyard-console-stale");
            return false;
        }

        if (!TrySaveDeployedShip(path, ship))
        {
            error = Loc.GetString("shipyard-console-store-failed");
            return false;
        }

        try
        {
            EvacuateCrew(ship);
        }
        catch (Exception e)
        {
            RestoreEvacuatedCrew(ship);
            _sawmill.Error($"Failed to evacuate crew from {ship} at {path}: {e}");
            error = Loc.GetString("shipyard-console-store-failed");
            return false;
        }

        _deployed.Remove(path);
        ForgetShuttleNumber(ship);
        QueueDel(ship);
        return true;
    }

    private void ReturnDeployed(Entity<ShipyardConsoleComponent> ent, EntityUid actor, VesselPrototype vessel,
        ResPath path)
    {
        var console = ent.Owner;
        if (TryStoreDeployedToHangar(path, out var error))
        {
            _popup.PopupCursor(Loc.GetString("shipyard-console-returned-to-hangar",
                ("vessel", LocalizedVesselName(vessel))), actor);
            _audio.PlayPvs(ent.Comp.ConfirmSound, console);
            UpdateUi(console, actor);
            return;
        }

        Deny(ent, actor, error ?? Loc.GetString("shipyard-console-store-failed"));
    }

    private bool Launch(Entity<ShipyardConsoleComponent> ent, EntityUid actor, VesselPrototype vessel,
        ResPath path, bool recall)
    {
        var console = ent.Owner;
        if (!TryGetDockTarget(console, vessel, out var station, out var stationData, out var targetGrid))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-invalid-station"));
            return false;
        }

        if (EnsureShipyardMap() is not { } shipyardMap)
            return false;

        Entity<MapGridComponent>? grid = null;
        try
        {
            var offset = new Vector2(SpawnOffsetX + _shuttleIndex, SpawnOffsetY);
            if (recall)
            {
                if (!_resources.UserData.TryReadAllText(path, out var saved))
                    return false;
                using var reader = new StringReader(SanitizeStoredShipForLoad(path, saved));
                _mapLoader.TryLoadGrid(shipyardMap, reader, path.ToString(), out grid, offset: offset);
            }
            else if (_resources.ContentFileExists(vessel.ShuttlePath))
                _mapLoader.TryLoadGrid(shipyardMap, vessel.ShuttlePath, out grid, offset: offset);

            if (grid is not { } loaded)
            {
                Deny(ent, actor, Loc.GetString("shipyard-console-load-failed"));
                return false;
            }

            var ship = loaded.Owner;
            EnableShipApcs(ship);
            // Remember hostile hull ownership across saves and recalls; pre-placed hostile
            // shuttles are tagged by map components and console markers in SectorStrikeSystem.
            TagHostileHull(ship, vessel);
            var baseName = recall ? MetaData(ship).EntityName : LocalizedVesselName(vessel);
            if (string.IsNullOrWhiteSpace(baseName))
                baseName = LocalizedVesselName(vessel);
            _metaData.SetEntityName(ship, baseName);
            _shuttleIndex += loaded.Comp.LocalAABB.Width + SpawnBuffer;
            if (!recall)
            {
                EntityManager.AddComponents(ship, vessel.AddComponents);
                FillAtmosphere(ship);
            }
            else
            {
                // Stored ships may predate an atmosphere or have been built in vacuum.
                _atmosphere.EnsureBreathableAtmosphere(ship);
            }

            // Taypan syndicate shipyard vessels spawn visible and targetable (full IFF stealth also blocks gun tracking).
            if (vessel.Group == VesselGroup.Syndicate && TryComp<IFFComponent>(ship, out var iff) &&
                (iff.Flags & IFFFlags.Hide) != 0)
            {
                _shuttle.RemoveIFFFlag(ship, IFFFlags.Hide, iff);
            }

            if (recall && TryComp<StoredShipDamageComponent>(ship, out var stored))
            {
                foreach (var (target, values) in stored.Damage)
                {
                    if (TryComp<DamageableComponent>(target, out var damageable))
                        _damage.SetDamageSpecifier((target, damageable), new DamageSpecifier { DamageDict = values });
                }
                RemComp<StoredShipDamageComponent>(ship);
            }

            var shuttle = EnsureComp<ShuttleComponent>(ship);
            _thrusters.ApplyDriveStats(ship);
            var vesselSize = EnsureComp<VesselSizeComponent>(ship);
            vesselSize.Size = vessel.Category;
            Dirty(ship, vesselSize);
            EntityManager.System<ShuttleTurretLoadSystem>().RecalculatePenalty(ship);

            if (TryComp<SectorDeflectorComponent>(ship, out var shield) && shield.ShuttleTier > 0)
            {
                if (TryComp<SectorDeflectorComponent>(targetGrid, out var home))
                {
                    shield.Typan = vessel.Group == VesselGroup.Syndicate || home.Typan;
                    shield.Pirate = vessel.Group == VesselGroup.BlackMarket || home.Pirate;
                }
                else
                {
                    shield.Typan = vessel.Group == VesselGroup.Syndicate;
                    shield.Pirate = vessel.Group == VesselGroup.BlackMarket;
                }
            }

            _shuttle.TryFTLDock(ship, shuttle, targetGrid);
            if (Transform(ship).MapID != Transform(targetGrid).MapID)
            {
                // Failed docking carried a whole vessel load; do not repeat it on the next click.
                ent.Comp.NextPurchaseTime = _timing.CurTime + TimeSpan.FromSeconds(10);
                Deny(ent, actor, Loc.GetString("shipyard-console-dock-failed"));
                return false;
            }

            if (vessel.Group == VesselGroup.Expedition)
                _station.AddGridToStation(station, ship, loaded.Comp, stationData);

            // Staged grids load with CanSplit disabled so a damaged hull arrives intact; restore splitting once deployed.
            loaded.Comp.CanSplit = true;
            AssignShuttleNumber(ship, baseName);
            _deployed.Add(path, ship);
            return true;
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to launch {vessel.ID}: {e}");
            return false;
        }
        finally
        {
            if (grid is { } failed && !_deployed.ContainsKey(path))
                QueueDel(failed.Owner);
        }
    }

    internal void SaveShips()
    {
        if (_ended)
            return;

        _ended = true;
        foreach (var (path, ship) in _deployed)
        {
            if (TerminatingOrDeleted(ship))
            {
                try
                {
                    if (_resources.UserData.Exists(path))
                        _resources.UserData.Delete(path);
                }
                catch (Exception e)
                {
                    _sawmill.Error($"Failed to store {ship} at {path}: {e}");
                }

                continue;
            }

            TrySaveDeployedShip(path, ship);
        }
    }

    private bool TrySaveDeployedShip(ResPath path, EntityUid ship)
    {
        try
        {
            using var writer = new StringWriter();
            VesselPrototype? vessel = null;
            if (TryParseFileName(path.Filename, out var vesselId, out _))
                _proto.TryIndex(vesselId, out vessel);
            var snapshot = EnsureComp<StoredShipDamageComponent>(ship);
            try
            {
                CaptureDamage(ship, snapshot, vessel);
                if (!TrySaveGridForPersistence(ship, writer))
                    return false;
            }
            finally
            {
                RemComp<StoredShipDamageComponent>(ship);
            }

            var temp = new ResPath($"{path}.tmp");
            _resources.UserData.CreateDir(path.Directory);
            using (var file = _resources.UserData.OpenWriteText(temp))
                file.Write(writer.ToString());
            // Keep the last complete snapshot until the replacement is ready.
            var backup = new ResPath($"{path}.bak");
            var files = _resources.UserData;
            if (files.Exists(path))
            {
                if (files.Exists(backup))
                    files.Delete(backup);
                files.Rename(path, backup);
            }

            try
            {
                files.Rename(temp, path);
            }
            catch
            {
                if (files.Exists(backup) && !files.Exists(path))
                    files.Rename(backup, path);
                throw;
            }

            if (files.Exists(backup))
                files.Delete(backup);
            return true;
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to store {ship} at {path}: {e}");
            return false;
        }
    }

    private void CaptureDamage(EntityUid parent, StoredShipDamageComponent snapshot, VesselPrototype? vessel)
    {
        // Only entities that will actually be serialized may appear in the snapshot. Loose items,
        // puddles, crew and save:false prototypes are skipped by the serializer, so their entity
        // references would turn into duplicate "invalid" keys and abort the whole grid save.
        foreach (var child in CollectPersistedEntities(parent))
        {
            if (child == parent)
                continue;
            if (TryComp<DamageableComponent>(child, out var damage) && damage.TotalDamage > 0)
                snapshot.Damage[child] = new(damage.Damage.DamageDict);
        }

        var missingParts = vessel == null ? 0 : CountMissingParts(parent, vessel);
        snapshot.MissingParts = missingParts;
        snapshot.StructuralDamage = missingParts * ShipyardShopSystem.StructuralDamagePerPart;
    }

    // A saved vessel may be docked or in transit. Those links point outside its grid.
    private void StripRoundLinks(AfterSerializationEvent ev)
    {
        if (_saving is not { } grid || !ev.Entities.Contains(grid))
            return;

        StripRoundLinks(ev.Node);
    }

    // Old stored snapshots may still carry invalid references or round links. Sanitize the parsed YAML
    // before loading so the entity deserializer does not log errors and stale links do not survive recall.
    private string SanitizeStoredShipForLoad(ResPath path, string saved)
    {
        try
        {
            using var yaml = new StringReader(saved);
            if (DataNodeParser.ParseYamlStream(yaml).FirstOrDefault()?.Root is not MappingDataNode root)
                return saved;

            StripRoundLinks(root);
            using var writer = new StringWriter();
            root.Write(writer);
            return writer.ToString();
        }
        catch (Exception e)
        {
            _sawmill.Warning($"Could not sanitize stored ship {path}: {e}");
            return saved;
        }
    }

    private static void StripRoundLinks(MappingDataNode root)
    {
        var validUids = new HashSet<string>();
        foreach (MappingDataNode uidGroup in root.Get<SequenceDataNode>("entities"))
        foreach (MappingDataNode uidEntity in uidGroup.Get<SequenceDataNode>("entities"))
        {
            if (uidEntity.TryGet<ValueDataNode>("uid", out var uidNode))
                validUids.Add(uidNode.Value);
        }

        foreach (MappingDataNode group in root.Get<SequenceDataNode>("entities"))
        foreach (MappingDataNode entity in group.Get<SequenceDataNode>("entities"))
        {
            if (!entity.TryGet<SequenceDataNode>("components", out var components))
                continue;

            for (var i = components.Count - 1; i >= 0; i--)
            {
                var component = (MappingDataNode) components[i];
                var typeName = component.Get<ValueDataNode>("type").Value;
                switch (typeName)
                {
                    case "StationMember":
                    case "FTL":
                        components.RemoveAt(i);
                        break;
                    case "ContainerContainer":
                        // A locker or bed may have held a player excluded from the snapshot.
                        if (!component.TryGet<MappingDataNode>("containers", out var containers))
                            break;
                        foreach (MappingDataNode container in containers.Values)
                        {
                            if (container.TryGet<ValueDataNode>("ent", out var slot) && slot.Value == "invalid")
                                container.Remove("ent");
                            if (!container.TryGet<SequenceDataNode>("ents", out var list))
                                continue;
                            for (var j = list.Count - 1; j >= 0; j--)
                            {
                                if (list[j] is ValueDataNode { Value: "invalid" })
                                    list.RemoveAt(j);
                            }
                        }
                        break;
                    case "Docking":
                        component.Remove("dockedWith");
                        component.Remove("dockJointId");
                        break;
                    case "Joint":
                        if (!component.TryGet<MappingDataNode>("joints", out var joints))
                            break;
                        foreach (var key in joints.Keys.ToList())
                        {
                            if (joints[key] is not MappingDataNode joint)
                                continue;
                            var validA = joint.TryGet<ValueDataNode>("bodyA", out var bodyA) &&
                                         validUids.Contains(bodyA.Value);
                            var validB = joint.TryGet<ValueDataNode>("bodyB", out var bodyB) &&
                                         validUids.Contains(bodyB.Value);
                            if (!validA || !validB)
                                joints.Remove(key);
                        }
                        if (joints.Count == 0)
                            components.RemoveAt(i);
                        break;
                    case "SuitSensor":
                        component.Remove("station");
                        component.Remove("user");
                        break;
                    case "Storage":
                        StripInvalidMappingKeys(component, "storedItems", validUids);
                        break;
                    case "DeviceLinkSource":
                        StripInvalidMappingKeys(component, "linkedPorts", validUids);
                        break;
                    case "MapGrid":
                        // Stored vessels must be staged as a single grid. Splitting a damaged hull on load
                        // strands off-grid chunks (and their devices) on the shipyard map, leaving cross-map
                        // DeviceList references on the main grid.
                        component["canSplit"] = new ValueDataNode("false");
                        break;
                    case "DeviceList":
                        StripInvalidSequence(component, "devices");
                        StripInvalidSequence(component, "configurators");
                        break;
                    case "DeviceNetwork":
                        StripInvalidSequence(component, "deviceLists");
                        StripInvalidSequence(component, "configurators");
                        break;
                    case "OreSilo":
                        StripInvalidSequence(component, "clients");
                        break;
                    case "Bin":
                        StripInvalidSequence(component, "items");
                        break;
                    case "Actions":
                        StripInvalidSequence(component, "actions");
                        break;
                    case "ActionGrant":
                        StripInvalidSequence(component, "actionEntities");
                        break;
                    case "Strap":
                        StripInvalidSequence(component, "buckledEntities");
                        break;
                    case "HealOnBuckle":
                        if (component.TryGet<ValueDataNode>("sleepAction", out var sleepAction) &&
                            !validUids.Contains(sleepAction.Value))
                            component.Remove("sleepAction");
                        break;
                }

                if (typeName != "Transform")
                    StripInvalidReferences(component);
            }
        }
    }

    private static void StripInvalidReferences(MappingDataNode node)
    {
        foreach (var (key, child) in node.Children.ToList())
        {
            if (key == "invalid" || child is ValueDataNode { Value: "invalid" })
            {
                node.Remove(key);
                continue;
            }

            if (child is MappingDataNode mapping)
                StripInvalidReferences(mapping);
            else if (child is SequenceDataNode sequence)
                StripInvalidSequenceValues(sequence);
        }
    }

    private static void StripInvalidSequenceValues(SequenceDataNode sequence)
    {
        for (var i = sequence.Count - 1; i >= 0; i--)
        {
            if (sequence[i] is ValueDataNode { Value: "invalid" })
            {
                sequence.RemoveAt(i);
                continue;
            }

            if (sequence[i] is MappingDataNode mapping)
                StripInvalidReferences(mapping);
            else if (sequence[i] is SequenceDataNode nested)
                StripInvalidSequenceValues(nested);
        }
    }

    private static void StripInvalidSequence(MappingDataNode component, string field)
    {
        if (!component.TryGet<SequenceDataNode>(field, out var list))
            return;

        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (list[i] is ValueDataNode { Value: "invalid" })
                list.RemoveAt(i);
        }
    }

    private static void StripInvalidMappingKeys(MappingDataNode component, string field, HashSet<string> validUids)
    {
        if (!component.TryGet<MappingDataNode>(field, out var mapping))
            return;

        foreach (var key in mapping.Keys.ToList())
        {
            if (!validUids.Contains(key))
                mapping.Remove(key);
        }
    }

    private bool IsCrew(EntityUid uid) =>
        HasComp<ActorComponent>(uid) ||
        TryComp<MindContainerComponent>(uid, out var mind) && (mind.HasMind || mind.LastMindStored != null);

    private void ExcludeUnpersisted(Entity<MetaDataComponent> entity, ref bool serializable)
    {
        if (!serializable || _saving == entity.Owner)
            return;

        if (!IsPersistedEntity(entity.Owner))
            serializable = false;
    }

    private void Deny(Entity<ShipyardConsoleComponent> ent, EntityUid actor, string message) =>
        Deny(ent.Owner, actor, message);

    private void Deny(EntityUid console, EntityUid actor, string message)
    {
        if (actor.Valid && Exists(actor))
            _popup.PopupCursor(message, actor);
        if (TryComp<ShipyardConsoleComponent>(console, out var comp))
            _audio.PlayPvs(comp.ErrorSound, console);
        UpdateUi(console, actor);
    }

    /// <summary>
    /// Fills a freshly loaded shuttle with standard breathable air.
    /// Frontier did this through a custom atmosphere prototype; RebuildGridAtmosphere gives
    /// the same baseline mix (and honours AtmosFixMarker tiles such as freezers).
    /// </summary>
    private void FillAtmosphere(EntityUid gridUid)
    {
        EnsureComp<GridAtmosphereComponent>(gridUid);
        EnsureComp<GasTileOverlayComponent>(gridUid);

        if (!TryComp<GridAtmosphereComponent>(gridUid, out var gridAtmos) ||
            !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return;

        _atmosphere.RebuildGridAtmosphere((gridUid, gridAtmos, gridComp));
    }
}
