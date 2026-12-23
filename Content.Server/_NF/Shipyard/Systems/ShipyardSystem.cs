// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.IO;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Database;
using Content.Server.Popups;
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
using Content.Shared.GameTicking;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind.Components;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Content.Shared._NF.Shipyard.BUI;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._NF.Shipyard;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.EntitySerialization;
using Robust.Shared.Log;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Events;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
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
    [Dependency] private readonly MapLoaderSystem _mapLoader = default!;
    [Dependency] private readonly ShuttleSystem _shuttle = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly IResourceManager _resources = default!;

    private readonly Dictionary<ResPath, EntityUid> _deployed = new();
    private int _round;
    private bool _ended;
    private EntityUid? _saving;

    private static ResPath OwnerDirectory(Guid owner) => new($"/Shipyard/{owner:N}");

    private static ResPath Slot(Guid owner, string vessel, int slot = 0) =>
        slot == 0
            ? new($"/Shipyard/{owner:N}/{vessel}.yml")
            : new($"/Shipyard/{owner:N}/{vessel}.{slot}.yml");

    private int GetSlotLimit(Guid owner)
    {
        var level = Math.Max(0, _donors.GetEffectiveSponsorLevel((NetUserId) owner));
        return 1 + level;
    }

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

    private static bool TryParseFileName(string fileName, out string vessel, out int slot)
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

    private int? FindFreeSlot(Guid owner, string vessel, int limit, SortedSet<int>? ownedSlots)
    {
        if ((ownedSlots?.Count ?? 0) >= limit)
            return null;

        for (var slot = 0; slot < limit; slot++)
        {
            if (ownedSlots?.Contains(slot) == true)
                continue;

            var path = Slot(owner, vessel, slot);
            if (!_deployed.ContainsKey(path) && !_resources.UserData.Exists(path))
                return slot;
        }

        return null;
    }

    private string LocalizedVesselName(VesselPrototype vessel) =>
        Loc.TryGetString(vessel.Name, out var name) ? name : vessel.Name;

    private ISawmill _sawmill = default!;

    private MapId? _shipyardMap;
    private float _shuttleIndex;

    private const float SpawnOffsetX = 500f;
    private const float SpawnOffsetY = 1f;
    private const float SpawnBuffer = 1f;

    public override void Initialize()
    {
        base.Initialize();

        _sawmill = Logger.GetSawmill("shipyard");

        SubscribeLocalEvent<ShipyardConsoleComponent, BoundUIOpenedEvent>(OnUIOpened);
        SubscribeLocalEvent<ShipyardConsoleComponent, ShipyardConsolePurchaseMessage>(OnPurchaseMessage);
        SubscribeLocalEvent<AfterSerializationEvent>(StripRoundLinks);
        SubscribeLocalEvent<RoundEndedEvent>(_ => SaveShips());
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    internal void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _deployed.Clear();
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

        var vessels = new List<ProtoId<VesselPrototype>>();
        foreach (var vessel in _proto.EnumeratePrototypes<VesselPrototype>())
        {
            if (vessel.Abstract || !comp.Groups.Contains(vessel.Group))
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
        var state = new ShipyardConsoleInterfaceState(balance, accessGranted, vessels, telecrystals);
        foreach (var id in vessels)
        {
            var vesselId = id.Id;
            var slots = ownedSlots.GetValueOrDefault(vesselId);
            var stored = 0;
            var deployed = 0;
            if (slots != null)
            {
                foreach (var slot in slots)
                {
                    var path = Slot(owner, vesselId, slot);
                    if (_deployed.ContainsKey(path))
                        deployed++;
                    else if (_resources.UserData.Exists(path))
                        stored++;
                }
            }

            var owned = stored + deployed;
            state.Availability.Add(new ShipyardVesselAvailability(id, stored, deployed, slotLimit,
                owned < slotLimit));
            if (stored > 0)
                state.Stored.Add(vesselId);
            if (deployed > 0)
                state.Deployed.Add(vesselId);
        }

        _ui.ServerSendUiMessage(uid, ShipyardConsoleUiKey.Shipyard, state, actor);
    }

    private void OnPurchaseMessage(Entity<ShipyardConsoleComponent> ent, ref ShipyardConsolePurchaseMessage args)
    {
        if (args.Actor is not { Valid: true } actor || !_payroll.CanUseShipyard(actor, ent.Owner, out var owner))
            return;

        var console = ent.Owner;
        var round = _round;
        var telecrystals = ent.Comp.Telecrystals;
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

        if (!ent.Comp.Groups.Contains(vessel.Group))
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

        var ownedSlots = GetOwnedSlots(owner).GetValueOrDefault(vessel.ID);
        var recall = args.Recall;
        int? selectedSlot;
        if (recall)
        {
            selectedSlot = FindRecallSlot(owner, vessel.ID, ownedSlots);
            if (selectedSlot == null)
            {
                UpdateUi(console, actor);
                return;
            }
        }
        else
        {
            selectedSlot = FindFreeSlot(owner, vessel.ID, GetSlotLimit(owner), ownedSlots);
            if (selectedSlot == null)
            {
                Deny(ent, actor, Loc.GetString("shipyard-console-slot-limit"));
                return;
            }
        }

        var path = Slot(owner, vessel.ID, selectedSlot.Value);
        if (_deployed.ContainsKey(path) || recall != _resources.UserData.Exists(path))
        {
            UpdateUi(console, actor);
            return;
        }

        bool Deliver()
        {
            if (!canDeliver() || _deployed.ContainsKey(path) || recall != _resources.UserData.Exists(path) ||
                !TryComp<ShipyardConsoleComponent>(console, out var current) || !current.Groups.Contains(vessel.Group) ||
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

    private bool Launch(Entity<ShipyardConsoleComponent> ent, EntityUid actor, VesselPrototype vessel,
        ResPath path, bool recall)
    {
        var console = ent.Owner;
        if (_station.GetOwningStation(console) is not { Valid: true } station ||
            !TryComp<StationDataComponent>(station, out var stationData) ||
            _station.GetLargestGrid((station, stationData)) is not { } largestGrid)
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-invalid-station"));
            return false;
        }

        // Consoles on outpost grids (trade mall, expedition lodge) dock to their own grid;
        // consoles on the main station keep docking to the largest station grid.
        var targetGrid = Transform(console).GridUid is { } consoleGrid && consoleGrid != largestGrid
            ? consoleGrid
            : largestGrid;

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
                using var reader = new StringReader(saved);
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
            _metaData.SetEntityName(ship, LocalizedVesselName(vessel));
            _shuttleIndex += loaded.Comp.LocalAABB.Width + SpawnBuffer;
            if (!recall)
            {
                EntityManager.AddComponents(ship, vessel.AddComponents);
                FillAtmosphere(ship);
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
            if (TryComp<ShipyardDriveComponent>(ship, out var drive))
                shuttle.BaseMaxLinearVelocity = drive.Speed;

            if (TryComp<SectorDeflectorComponent>(ship, out var shield) && shield.ShuttleTier > 0)
            {
                shield.Typan = vessel.Group == VesselGroup.Syndicate ||
                    (TryComp<SectorDeflectorComponent>(targetGrid, out var home) && home.Typan);
            }

            _shuttle.TryFTLDock(ship, shuttle, targetGrid);
            if (Transform(ship).MapID != Transform(targetGrid).MapID)
            {
                Deny(ent, actor, Loc.GetString("shipyard-console-dock-failed"));
                return false;
            }

            if (vessel.Group == VesselGroup.Expedition)
                _station.AddGridToStation(station, ship, loaded.Comp, stationData);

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
            try
            {
                if (TerminatingOrDeleted(ship))
                {
                    if (_resources.UserData.Exists(path))
                        _resources.UserData.Delete(path);
                    continue;
                }

                using var writer = new StringWriter();
                _saving = ship;
                _mapLoader.OnIsSerializable += ExcludeCrew;
                try
                {
                    var snapshot = EnsureComp<StoredShipDamageComponent>(ship);
                    CaptureDamage(ship, snapshot);
                    if (!_mapLoader.TrySaveGrid(ship, writer, new SerializationOptions
                        { MissingEntityBehaviour = MissingEntityBehaviour.Ignore }))
                        continue;
                }
                finally
                {
                    _saving = null;
                    _mapLoader.OnIsSerializable -= ExcludeCrew;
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
            }
            catch (Exception e)
            {
                _sawmill.Error($"Failed to store {ship} at {path}: {e}");
            }
        }
    }

    private void CaptureDamage(EntityUid parent, StoredShipDamageComponent snapshot)
    {
        var children = Transform(parent).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (IsCrew(child))
                continue;

            if (TryComp<DamageableComponent>(child, out var damage) && damage.TotalDamage > 0)
                snapshot.Damage[child] = new(damage.Damage.DamageDict);

            CaptureDamage(child, snapshot);
        }
    }

    // A saved vessel may be docked or in transit. Those links point outside its grid.
    private void StripRoundLinks(AfterSerializationEvent ev)
    {
        if (_saving is not { } grid || !ev.Entities.Contains(grid))
            return;

        foreach (MappingDataNode group in ev.Node.Get<SequenceDataNode>("entities"))
        foreach (MappingDataNode entity in group.Get<SequenceDataNode>("entities"))
        {
            if (!entity.TryGet<SequenceDataNode>("components", out var components))
                continue;

            for (var i = components.Count - 1; i >= 0; i--)
            {
                var component = (MappingDataNode) components[i];
                switch (component.Get<ValueDataNode>("type").Value)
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
                }
            }
        }
    }

    private bool IsCrew(EntityUid uid) =>
        HasComp<ActorComponent>(uid) ||
        TryComp<MindContainerComponent>(uid, out var mind) && (mind.HasMind || mind.LastMindStored != null);

    private void ExcludeCrew(Entity<MetaDataComponent> entity, ref bool serializable)
    {
        if (IsCrew(entity.Owner))
            serializable = false;
    }

    private void Deny(Entity<ShipyardConsoleComponent> ent, EntityUid actor, string message)
    {
        _popup.PopupCursor(message, actor);
        _audio.PlayPvs(ent.Comp.ErrorSound, ent);
        UpdateUi(ent.Owner, actor);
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
