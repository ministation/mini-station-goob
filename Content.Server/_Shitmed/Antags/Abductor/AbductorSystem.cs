// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Actions;
using Content.Server.DoAfter;
using Content.Server.Shuttles.Components;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared._Shitmed.Antags.Abductor;
using Content.Shared.Eye;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Interaction.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.UserInterface;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Station.Components;
using Robust.Server.GameObjects;
using Content.Shared.Tag;
using Robust.Server.Containers;
using Robust.Shared.Map;

namespace Content.Server._Shitmed.Antags.Abductor;

public sealed partial class AbductorSystem : SharedAbductorSystem
{
    [Dependency] private readonly StationSystem _stationSystem = default!;
    [Dependency] private readonly EntityManager _entityManager = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly UserInterfaceSystem _uiSystem = default!;
    [Dependency] private readonly SharedEyeSystem _eye = default!;
    [Dependency] private readonly SharedMoverController _mover = default!;
    [Dependency] private readonly ActionsSystem _actions = default!;
    [Dependency] private readonly DoAfterSystem _doAfter = default!;
    [Dependency] private readonly TransformSystem _xformSys = default!;
    [Dependency] private readonly TagSystem _tags = default!;
    [Dependency] private readonly EntityLookupSystem _entityLookup = default!;
    [Dependency] private readonly ContainerSystem _container = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedVirtualItemSystem _virtualItem = default!;

    // Mini: these stations are off-limits to abductor teleports (CentCom, Taipan, Lavaland tribe).
    private static readonly HashSet<string> OffLimitStations =
    [
        "NanotrasenCentralCommand",
        "CentralCommandStation",
        "StandardTypanStation",
        "LavalandTribeStation",
    ];

    public override void Initialize()
    {
        SubscribeLocalEvent<AbductorHumanObservationConsoleComponent, BeforeActivatableUIOpenEvent>(OnBeforeActivatableUIOpen);
        SubscribeLocalEvent<AbductorHumanObservationConsoleComponent, ActivatableUIOpenAttemptEvent>(OnActivatableUIOpenAttempt);
        Subs.BuiEvents<AbductorHumanObservationConsoleComponent>(AbductorCameraConsoleUIKey.Key, subs => subs.Event<AbductorBeaconChosenBuiMsg>(OnAbductorBeaconChosenBuiMsg));
        InitializeActions();
        InitializeGizmo();
        InitializeConsole();
        InitializeVest();
        InitializeVictim();
        InitializePolymorph();
        base.Initialize();
    }

    private void OnAbductorBeaconChosenBuiMsg(Entity<AbductorHumanObservationConsoleComponent> ent, ref AbductorBeaconChosenBuiMsg args)
    {
        OnCameraExit(args.Actor);
        if (ent.Comp.RemoteEntityProto != null)
        {
            if (!_entityManager.TryGetEntity(args.Beacon.NetEnt, out var beacon) || beacon is not { } beaconUid)
                return;

            if (!HasComp<NavMapBeaconComponent>(beaconUid) || IsOffLimitCoordinates(Transform(beaconUid).Coordinates))
                return;

            var eye = SpawnAtPosition(ent.Comp.RemoteEntityProto, Transform(beaconUid).Coordinates);
            ent.Comp.RemoteEntity = GetNetEntity(eye);

            if (TryComp<HandsComponent>(args.Actor, out var handsComponent))
            {
                foreach (var hand in _hands.EnumerateHands((args.Actor, handsComponent)))
                {
                    if (!_hands.TryGetHeldItem((args.Actor, handsComponent), hand, out var held))
                        continue;

                    if (HasComp<UnremoveableComponent>(held))
                        continue;

                    _hands.DoDrop((args.Actor, handsComponent), hand);
                }

                if (_virtualItem.TrySpawnVirtualItemInHand(ent.Owner, args.Actor, out var virtItem1))
                {
                    EnsureComp<UnremoveableComponent>(virtItem1.Value);
                }

                if (_virtualItem.TrySpawnVirtualItemInHand(ent.Owner, args.Actor, out var virtItem2))
                {
                    EnsureComp<UnremoveableComponent>(virtItem2.Value);
                }
            }

            var visibility = EnsureComp<VisibilityComponent>(eye);

            Dirty(ent);

            if (TryComp(args.Actor, out EyeComponent? eyeComp))
            {
                _eye.SetVisibilityMask(args.Actor, eyeComp.VisibilityMask | (int) VisibilityFlags.Abductor, eyeComp);
                _eye.SetTarget(args.Actor, eye, eyeComp);
                _eye.SetDrawFov(args.Actor, false);
                _eye.SetRotation(args.Actor, Angle.Zero, eyeComp);
                if (!HasComp<StationAiOverlayComponent>(args.Actor))
                    AddComp(args.Actor, new StationAiOverlayComponent { AllowCrossGrid = true });
                if (!TryComp(eye, out RemoteEyeSourceContainerComponent? remoteEyeSourceContainerComponent))
                {
                    remoteEyeSourceContainerComponent = new RemoteEyeSourceContainerComponent { Actor = args.Actor };
                    AddComp(eye, remoteEyeSourceContainerComponent);
                }
                else
                    remoteEyeSourceContainerComponent.Actor = args.Actor;
                Dirty(eye, remoteEyeSourceContainerComponent);
                Dirty(args.Actor, eyeComp);
            }

            AddActions(args);

            _mover.SetRelay(args.Actor, eye);
        }
    }

    private void OnCameraExit(EntityUid actor)
    {
        if (TryComp<RelayInputMoverComponent>(actor, out var comp)
            && TryComp<AbductorScientistComponent>(actor, out var abductorComp))
        {
            var relay = comp.RelayEntity;
            RemComp(actor, comp);

            if (abductorComp.Console != null)
                _virtualItem.DeleteInHandsMatching(actor, abductorComp.Console.Value);

            if (TryComp(actor, out EyeComponent? eyeComp))
            {
                if (HasComp<StationAiOverlayComponent>(actor))
                    RemComp<StationAiOverlayComponent>(actor);

                _eye.SetVisibilityMask(actor, eyeComp.VisibilityMask ^ (int) VisibilityFlags.Abductor, eyeComp);
                _eye.SetDrawFov(actor, true);
                _eye.SetTarget(actor, null, eyeComp);
            }
            RemoveActions(actor);
            QueueDel(relay);
        }
    }

    private void OnBeforeActivatableUIOpen(Entity<AbductorHumanObservationConsoleComponent> ent, ref BeforeActivatableUIOpenEvent args)
    {
        if (!TryComp<AbductorScientistComponent>(args.User, out var abductorComp))
            return;


        abductorComp.Console = ent.Owner;
        var stations = _stationSystem.GetStations();
        var result = new Dictionary<int, StationBeacons>();

        foreach (var station in stations)
        {
            // Mini: no camera beacons on CentCom, Taipan or Lavaland, so no abduction trips there.
            if (MetaData(station).EntityPrototype?.ID is { } stationProto
                && OffLimitStations.Contains(stationProto))
                continue;

            if (_stationSystem.GetLargestGrid(station) is not { } grid
                || !TryComp(station, out MetaDataComponent? stationMetaData))
                continue;

            var mapId = Transform(grid).MapID;

            if (!_entityManager.TryGetComponent<NavMapComponent>(grid, out var navMap))
                continue;

            result.Add(station.Id, new StationBeacons
            {
                Name = stationMetaData.EntityName,
                StationId = station.Id,
                Beacons = [.. navMap.Beacons.Values],
            });
        }

        _uiSystem.SetUiState(ent.Owner, AbductorCameraConsoleUIKey.Key, new AbductorCameraConsoleBuiState() { Stations = result });
    }

    internal static bool IsOffLimitStationProto(string? prototypeId) =>
        prototypeId != null && OffLimitStations.Contains(prototypeId);

    private bool IsOffLimitStation(EntityUid station) =>
        IsOffLimitStationProto(MetaData(station).EntityPrototype?.ID);

    private bool IsOffLimitEntity(EntityUid entity)
    {
        if (TerminatingOrDeleted(entity))
            return true;

        if (_stationSystem.GetOwningStation(entity) is { } station && IsOffLimitStation(station))
            return true;

        return IsOnCentCommMap(Transform(entity).MapID);
    }

    private bool IsOffLimitCoordinates(EntityCoordinates coords)
    {
        if (!coords.IsValid(EntityManager))
            return true;

        if (_stationSystem.GetOwningStation(coords.EntityId) is { } station && IsOffLimitStation(station))
            return true;

        var mapCoords = _xformSys.ToMapCoordinates(coords);
        if (_map.TryFindGridAt(mapCoords, out var gridUid, out _)
            && _stationSystem.GetOwningStation(gridUid) is { } gridStation
            && IsOffLimitStation(gridStation))
        {
            return true;
        }

        return IsOnCentCommMap(mapCoords.MapId);
    }

    private bool IsOnCentCommMap(MapId mapId)
    {
        var query = EntityQueryEnumerator<StationCentcommComponent>();
        while (query.MoveNext(out _, out var centcomm))
        {
            if (centcomm.Entity is { } grid && Exists(grid) && Transform(grid).MapID == mapId)
                return true;
        }

        return false;
    }

    private void OnActivatableUIOpenAttempt(Entity<AbductorHumanObservationConsoleComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!HasComp<AbductorScientistComponent>(args.User))
            args.Cancel();
    }

}
