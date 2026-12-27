// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Pinpointer;
using Content.Shared.IdentityManagement;
using Content.Shared.Materials.OreSilo;
using Robust.Server.GameStates;
using Robust.Shared.Map.Events;
using Robust.Shared.Player;

namespace Content.Server.Materials;

/// <inheritdoc/>
public sealed class OreSiloSystem : SharedOreSiloSystem
{
    [Dependency] private readonly EntityLookupSystem _entityLookup = default!;
    [Dependency] private readonly NavMapSystem _navMap = default!;
    [Dependency] private readonly PvsOverrideSystem _pvsOverride = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _userInterface = default!;

    private const float OreSiloPreloadRangeSquared = 225f; // ~1 screen

    private readonly HashSet<Entity<OreSiloClientComponent>> _clientLookup = new();
    private readonly HashSet<(NetEntity, string, string)> _clientInformation = new();
    private readonly HashSet<EntityUid> _silosToAdd = new();
    private readonly HashSet<EntityUid> _silosToRemove = new();

    public override void Initialize()
    {
        base.Initialize();

        // Массовое управление клиентами требует поиска сущностей по гриду/дистанции,
        // поэтому обрабатываем его только на сервере.
        SubscribeLocalEvent<OreSiloComponent, ConnectAllOreSiloClientsMessage>(OnConnectAll);
        SubscribeLocalEvent<OreSiloComponent, DisconnectAllOreSiloClientsMessage>(OnDisconnectAll);
        SubscribeLocalEvent<BeforeSerializationEvent>(OnBeforeSerialization);
        SubscribeLocalEvent<OreSiloClientComponent, ComponentStartup>(OnClientStartup);
    }

    /// <summary>
    /// Подключает к сило все совместимые машины в радиусе действия,
    /// которые ещё не привязаны ни к какому хранилищу.
    /// </summary>
    private void OnConnectAll(Entity<OreSiloComponent> ent, ref ConnectAllOreSiloClientsMessage args)
    {
        // В выборку EntityLookup попадают только сущности с OreSiloClientComponent.
        _clientLookup.Clear();
        _entityLookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.Range, _clientLookup);

        foreach (var client in _clientLookup)
        {
            if (TerminatingOrDeleted(client.Owner))
                continue;

            // Уже подключена (к этому или другому сило) — пропускаем.
            if (client.Comp.Silo is { Valid: true } silo && !TerminatingOrDeleted(silo))
                continue;

            // TryConnectClient сам проверит грид, питание и дистанцию.
            TryConnectClient(ent, client.Owner);
        }

        // Один раз обновляем окно, а не после каждой машины.
        UpdateOreSiloUi(ent);
    }

    /// <summary>
    /// Отключает от сило все машины, которые сейчас подключены.
    /// </summary>
    private void OnDisconnectAll(Entity<OreSiloComponent> ent, ref DisconnectAllOreSiloClientsMessage args)
    {
        // Защита от пустого списка: просто обновим интерфейс и выйдем.
        if (ent.Comp.Clients.Count == 0)
        {
            UpdateOreSiloUi(ent);
            return;
        }

        // Копия нужна, потому что TryDisconnectClient изменяет ent.Comp.Clients.
        var clients = new List<EntityUid>(ent.Comp.Clients);
        foreach (var client in clients)
        {
            TryDisconnectClient(ent, client);
        }

        UpdateOreSiloUi(ent);
    }

    // Старые снимки кораблей могли записать silo: invalid или ссылку на удалённое сило.
    // Связь с несуществующим сило не должна попадать в PVS-оверрайды и UI.
    private void OnClientStartup(Entity<OreSiloClientComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Silo is not { } silo)
            return;

        if (!silo.IsValid() || TerminatingOrDeleted(silo) || !HasComp<OreSiloComponent>(silo))
        {
            ent.Comp.Silo = null;
            Dirty(ent);
        }
    }

    // Не сохранять ссылку на сило, которое не попадает в сохранение (другая сетка или уже удалено):
    // иначе entity_serializer пишет "silo: invalid", а entity_deserializer логирует ошибку при загрузке.
    private void OnBeforeSerialization(BeforeSerializationEvent ev)
    {
        var query = EntityQueryEnumerator<OreSiloClientComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var client, out _))
        {
            if (client.Silo is not { } silo ||
                !IsSaved(uid, ev.Entities) ||
                IsSaved(silo, ev.Entities))
                continue;

            client.Silo = null;
            Dirty(uid, client);
        }
    }

    /// <summary>
    /// Входит ли сущность в текущее сохранение: она сохраняемая и является корнем сохранения
    /// или его потомком по Transform.
    /// </summary>
    private bool IsSaved(EntityUid uid, HashSet<EntityUid> roots)
    {
        while (uid.IsValid())
        {
            if (!TryComp(uid, out MetaDataComponent? meta) ||
                meta.EntityLifeStage >= EntityLifeStage.Terminating ||
                meta.EntityPrototype?.MapSavable == false)
                return false;

            if (roots.Contains(uid))
                return true;

            if (!TryComp(uid, out TransformComponent? xform))
                return false;

            uid = xform.ParentUid;
        }

        return false;
    }

    protected override void UpdateOreSiloUi(Entity<OreSiloComponent> ent)
    {
        if (!_userInterface.IsUiOpen(ent.Owner, OreSiloUiKey.Key))
            return;
        _clientLookup.Clear();
        _clientInformation.Clear();

        if (ent.Comp.Clients.RemoveWhere(c => TerminatingOrDeleted(c) || !HasComp<OreSiloClientComponent>(c)) > 0) // Goob
            Dirty(ent);

        var xform = Transform(ent);

        // Sneakily uses override with TComponent parameter
        _entityLookup.GetEntitiesInRange(xform.Coordinates, ent.Comp.Range, _clientLookup);

        foreach (var client in _clientLookup)
        {
            // don't show already-linked clients.
            if (client.Comp.Silo is { Valid: true } silo && !TerminatingOrDeleted(silo))
                continue;

            var netEnt = GetNetEntity(client);
            var name = Identity.Name(client, EntityManager);
            var beacon = _navMap.GetNearestBeaconString(client.Owner, onlyName: true);

            var txt = Loc.GetString("ore-silo-ui-itemlist-entry",
                ("name", name),
                ("beacon", beacon),
                ("linked", ent.Comp.Clients.Contains(client)),
                ("inRange", true));

            _clientInformation.Add((netEnt, txt, beacon));
        }

        // Get all clients of this silo, including those out of range.
        foreach (var client in ent.Comp.Clients)
        {
            var netEnt = GetNetEntity(client);
            var name = Identity.Name(client, EntityManager);
            var beacon = _navMap.GetNearestBeaconString(client, onlyName: true);
            var inRange = CanTransmitMaterials((ent, ent), client);

            var txt = Loc.GetString("ore-silo-ui-itemlist-entry",
                ("name", name),
                ("beacon", beacon),
                ("linked", ent.Comp.Clients.Contains(client)),
                ("inRange", inRange));

            _clientInformation.Add((netEnt, txt, beacon));
        }

        _userInterface.SetUiState(ent.Owner, OreSiloUiKey.Key, new OreSiloBuiState(_clientInformation));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Solving an annoying problem: we need to send the silo to people who are near the silo so that
        // Things don't start wildly mispredicting. We do this as cheaply as possible via grid-based local-pos checks.
        // Sloth okay-ed this in the interim until a better solution comes around.

        var actorQuery = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actorQuery.MoveNext(out _, out var actorComp, out var actorXform))
        {
            _silosToAdd.Clear();
            _silosToRemove.Clear();

            var clientQuery = EntityQueryEnumerator<OreSiloClientComponent, TransformComponent>();
            while (clientQuery.MoveNext(out _, out var clientComp, out var clientXform))
            {
                if (clientComp.Silo is not { Valid: true } silo || TerminatingOrDeleted(silo))
                    continue;

                // We limit it to same-grid checks only for peak perf
                if (actorXform.GridUid != clientXform.GridUid)
                    continue;

                if ((actorXform.LocalPosition - clientXform.LocalPosition).LengthSquared() <= OreSiloPreloadRangeSquared)
                {
                    _silosToAdd.Add(silo);
                }
                else
                {
                    _silosToRemove.Add(silo);
                }
            }

            foreach (var toRemove in _silosToRemove)
            {
                _pvsOverride.RemoveSessionOverride(toRemove, actorComp.PlayerSession);
            }
            foreach (var toAdd in _silosToAdd)
            {
                _pvsOverride.AddSessionOverride(toAdd, actorComp.PlayerSession);
            }
        }
    }
}
