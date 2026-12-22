// SPDX-License-Identifier: AGPL-3.0-or-later

// Adapted from New Frontiers shipyard for Mini Station: pays from the station cargo budget
// instead of a personal bank account and drops deeds/records/vouchers.
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Cargo.Systems;
using Content.Server.Popups;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.BUI;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>
/// Handles shipyard console UI state and vessel purchases paid from the station primary cargo account.
/// </summary>
public sealed class ShipyardSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly AtmosphereSystem _atmosphere = default!;
    [Dependency] private readonly CargoSystem _cargo = default!;
    [Dependency] private readonly MapLoaderSystem _mapLoader = default!;
    [Dependency] private readonly ShuttleSystem _shuttle = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly IResourceManager _resources = default!;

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
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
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
        UpdateUi(ent, args.Actor);
    }

    private void UpdateUi(EntityUid uid, EntityUid actor, ShipyardConsoleComponent? comp = null)
    {
        if (!Resolve(uid, ref comp, false))
            return;

        var balance = 0;
        if (_station.GetOwningStation(uid) is { Valid: true } station &&
            TryComp<StationBankAccountComponent>(station, out var bank))
        {
            balance = _cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount);
        }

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
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });

        _ui.SetUiState(uid, ShipyardConsoleUiKey.Shipyard,
            new ShipyardConsoleInterfaceState(balance, accessGranted, vessels));
    }

    private void OnPurchaseMessage(Entity<ShipyardConsoleComponent> ent, ref ShipyardConsolePurchaseMessage args)
    {
        if (args.Actor is not { Valid: true } actor)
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

        if (!_proto.TryIndex(args.Vessel, out var vessel))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-invalid-vessel"));
            return;
        }

        if (!ent.Comp.Groups.Contains(vessel.Group))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-not-offered"));
            return;
        }

        if (vessel.Price <= 0)
        {
            _sawmill.Warning($"Vessel {vessel.ID} has non-positive price {vessel.Price}; refusing purchase.");
            Deny(ent, actor, Loc.GetString("shipyard-console-invalid-vessel"));
            return;
        }

        if (_station.GetOwningStation(console) is not { Valid: true } station ||
            !TryComp<StationDataComponent>(station, out var stationData) ||
            _station.GetLargestGrid((station, stationData)) is not { } largestGrid)
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-invalid-station"));
            return;
        }

        // Consoles on outpost grids (trade mall, expedition lodge) dock to their own grid;
        // consoles on the main station keep docking to the largest station grid.
        var targetGrid = Transform(console).GridUid is { } consoleGrid && consoleGrid != largestGrid
            ? consoleGrid
            : largestGrid;

        if (!TryComp<StationBankAccountComponent>(station, out var bank) ||
            !_cargo.TryGetAccount((station, bank), bank.PrimaryAccount, out var balance))
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-no-bank"));
            return;
        }

        if (balance < vessel.Price)
        {
            Deny(ent, actor, Loc.GetString("shipyard-console-insufficient-funds", ("cost", vessel.Price)));
            return;
        }

        // Charge first; every failure below refunds the full price.
        _cargo.UpdateBankAccount((station, bank), -vessel.Price, bank.PrimaryAccount);

        // Missing map files are a configuration problem; avoid logging a map loader error in that case.
        if (!_resources.ContentFileExists(vessel.ShuttlePath))
        {
            _sawmill.Warning($"Vessel {vessel.ID} points to missing map file {vessel.ShuttlePath}");
            Refund(station, bank, vessel.Price);
            Deny(ent, actor, Loc.GetString("shipyard-console-load-failed"));
            return;
        }

        if (EnsureShipyardMap() is not { } shipyardMap ||
            !_mapLoader.TryLoadGrid(shipyardMap, vessel.ShuttlePath, out var grid,
                offset: new Vector2(SpawnOffsetX + _shuttleIndex, SpawnOffsetY)))
        {
            _sawmill.Error($"Unable to spawn vessel {vessel.ID} from {vessel.ShuttlePath}");
            Refund(station, bank, vessel.Price);
            Deny(ent, actor, Loc.GetString("shipyard-console-load-failed"));
            return;
        }

        var shuttleUid = grid.Value.Owner;
        _shuttleIndex += grid.Value.Comp.LocalAABB.Width + SpawnBuffer;

        EntityManager.AddComponents(shuttleUid, vessel.AddComponents);
        var shuttleComp = EnsureComp<ShuttleComponent>(shuttleUid);
        FillAtmosphere(shuttleUid);

        _shuttle.TryFTLDock(shuttleUid, shuttleComp, targetGrid);

        // TryFTLDock returns false when it falls back to proximity, so verify the grid actually moved.
        if (Transform(shuttleUid).MapID != Transform(targetGrid).MapID)
        {
            _sawmill.Error($"Failed to dock vessel {vessel.ID} to {ToPrettyString(targetGrid)}");
            QueueDel(shuttleUid);
            Refund(station, bank, vessel.Price);
            Deny(ent, actor, Loc.GetString("shipyard-console-dock-failed"));
            return;
        }

        // Expedition consoles resolve offers and the return route through the owning station.
        if (vessel.Group == VesselGroup.Expedition)
            _station.AddGridToStation(station, shuttleUid, grid.Value.Comp, stationData);

        _sawmill.Info($"{ToPrettyString(actor)} purchased vessel {vessel.ID} at {ToPrettyString(console)} for {vessel.Price}");
        _popup.PopupCursor(Loc.GetString("shipyard-console-purchased", ("vessel", vessel.Name)), actor);
        _audio.PlayPvs(ent.Comp.ConfirmSound, console);
        UpdateUi(console, actor, ent.Comp);
    }

    private void Refund(EntityUid station, StationBankAccountComponent bank, int amount)
    {
        _cargo.UpdateBankAccount((station, bank), amount, bank.PrimaryAccount);
    }

    private void Deny(Entity<ShipyardConsoleComponent> ent, EntityUid actor, string message)
    {
        _popup.PopupCursor(message, actor);
        _audio.PlayPvs(ent.Comp.ErrorSound, ent);
        UpdateUi(ent.Owner, actor, ent.Comp);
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
