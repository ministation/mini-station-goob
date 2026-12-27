// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Silo;
using Content.Shared.Power.EntitySystems;
using JetBrains.Annotations;
using Robust.Shared.Utility;

namespace Content.Shared.Materials.OreSilo;

public abstract class SharedOreSiloSystem : EntitySystem
{
    [Dependency] private readonly SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private readonly SharedPowerReceiverSystem _powerReceiver = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private EntityQuery<OreSiloClientComponent> _clientQuery;
    private EntityQuery<SiloUtilizerComponent> _utilizerQuery;

    /// <inheritdoc/>
    public override void Initialize()
    {
        SubscribeLocalEvent<OreSiloComponent, ToggleOreSiloClientMessage>(OnToggleOreSiloClient);
        SubscribeLocalEvent<OreSiloComponent, ComponentShutdown>(OnSiloShutdown);
        Subs.BuiEvents<OreSiloComponent>(OreSiloUiKey.Key,
            subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnBoundUIOpened);
        });


        SubscribeLocalEvent<OreSiloClientComponent, GetStoredMaterialsEvent>(OnGetStoredMaterials);
        SubscribeLocalEvent<OreSiloClientComponent, ConsumeStoredMaterialsEvent>(OnConsumeStoredMaterials);
        SubscribeLocalEvent<OreSiloClientComponent, ComponentShutdown>(OnClientShutdown);

        _clientQuery = GetEntityQuery<OreSiloClientComponent>();
        _utilizerQuery = GetEntityQuery<SiloUtilizerComponent>();
    }

    private void OnToggleOreSiloClient(Entity<OreSiloComponent> ent, ref ToggleOreSiloClientMessage args)
    {
        var client = GetEntity(args.Client);

        if (!_clientQuery.TryComp(client, out _))
            return;

        // Переключаем состояние одной машины и один раз обновляем интерфейс.
        if (ent.Comp.Clients.Contains(client))
            TryDisconnectClient(ent, client);
        else
            TryConnectClient(ent, client);

        UpdateOreSiloUi(ent);
    }

    /// <summary>
    /// Подключает машину к сило: переливает её локальные материалы в общий пул
    /// и запоминает связь в <see cref="OreSiloComponent.Clients"/>.
    /// </summary>
    /// <returns><c>true</c>, если машина была подключена.</returns>
    protected bool TryConnectClient(Entity<OreSiloComponent> silo, EntityUid client)
    {
        // Защита от удалённых сущностей и машин без нужного компонента.
        if (TerminatingOrDeleted(client) || !_clientQuery.TryComp(client, out var clientComp))
            return false;

        // Уже подключена к этому сило — повторно не подключаем.
        if (silo.Comp.Clients.Contains(client))
            return false;

        // Уже подключена к другому сило — не воруем её у соседнего хранилища.
        if (clientComp.Silo is { Valid: true } existingSilo && !TerminatingOrDeleted(existingSilo))
            return false;

        // Проверяем питание, грид и дистанцию.
        if (!CanTransmitMaterials((silo.Owner, silo.Comp), client))
            return false;

        // Переносим содержимое локального хранилища машины в сило.
        var clientMats = _materialStorage.GetStoredMaterials(client, true);
        var inverseMats = new Dictionary<string, int>();
        foreach (var (mat, amount) in clientMats)
        {
            inverseMats.Add(mat, -amount);
        }
        _materialStorage.TryChangeMaterialAmount(client, inverseMats, localOnly: true);
        _materialStorage.TryChangeMaterialAmount(silo.Owner, clientMats);

        silo.Comp.Clients.Add(client);
        Dirty(silo);
        clientComp.Silo = silo;
        Dirty(client, clientComp);

        return true;
    }

    /// <summary>
    /// Отключает машину от сило. Общий пул при этом не трогаем — материалы уже в сило.
    /// </summary>
    /// <returns><c>true</c>, если машина была отключена.</returns>
    protected bool TryDisconnectClient(Entity<OreSiloComponent> silo, EntityUid client)
    {
        if (!silo.Comp.Clients.Remove(client))
            return false;

        if (_clientQuery.TryComp(client, out var clientComp))
        {
            // Ссылку очищаем только если она ведёт именно на это сило.
            if (clientComp.Silo == silo.Owner)
            {
                clientComp.Silo = null;
                Dirty(client, clientComp);
            }
        }

        Dirty(silo);
        return true;
    }

    private void OnBoundUIOpened(Entity<OreSiloComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateOreSiloUi(ent);
    }

    private void OnSiloShutdown(Entity<OreSiloComponent> ent, ref ComponentShutdown args)
    {
        foreach (var client in ent.Comp.Clients)
        {
            if (!_clientQuery.TryComp(client, out var comp))
                continue;

            comp.Silo = null;
            Dirty(client, comp);
        }
    }

    protected virtual void UpdateOreSiloUi(Entity<OreSiloComponent> ent)
    {

    }

    private void OnGetStoredMaterials(Entity<OreSiloClientComponent> ent, ref GetStoredMaterialsEvent args)
    {
        if (args.LocalOnly)
            return;

        // Typan lathes inherit OreSiloClient from BaseLathe and also use Goob SiloUtilizer.
        // Prefer the active Goob silo link to avoid double-counting materials.
        if (HasActiveSiloUtilizer(ent.Owner))
            return;

        if (ent.Comp.Silo is not { Valid: true } silo || TerminatingOrDeleted(silo))
            return;

        if (!CanTransmitMaterials(silo, ent))
            return;

        var materials = _materialStorage.GetStoredMaterials(silo);

        foreach (var (mat, amount) in materials)
        {
            // Don't supply materials that they don't usually have access to.
            if (!_materialStorage.IsMaterialWhitelisted((args.Entity, args.Entity), mat))
                continue;

            var existing = args.Materials.GetOrNew(mat);
            args.Materials[mat] = existing + amount;
        }
    }

    private void OnConsumeStoredMaterials(Entity<OreSiloClientComponent> ent, ref ConsumeStoredMaterialsEvent args)
    {
        if (args.LocalOnly)
            return;

        if (HasActiveSiloUtilizer(ent.Owner))
            return;

        if (ent.Comp.Silo is not { Valid: true } silo || TerminatingOrDeleted(silo) ||
            !TryComp<MaterialStorageComponent>(silo, out var materialStorage))
            return;

        if (!CanTransmitMaterials(silo, ent))
            return;

        foreach (var (mat, amount) in args.Materials)
        {
            if (!_materialStorage.TryChangeMaterialAmount(silo, mat, amount, materialStorage))
                continue;
            args.Materials[mat] = 0;
        }
    }

    private bool HasActiveSiloUtilizer(EntityUid uid)
    {
        return _utilizerQuery.TryComp(uid, out var utilizer) && utilizer.Silo != null;
    }

    private void OnClientShutdown(Entity<OreSiloClientComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp<OreSiloComponent>(ent.Comp.Silo, out var silo))
            return;

        silo.Clients.Remove(ent);
        Dirty(ent.Comp.Silo.Value, silo);
        UpdateOreSiloUi((ent.Comp.Silo.Value, silo));
    }

    /// <summary>
    /// Checks if a given client fulfills the criteria to link/receive materials from an ore silo.
    /// </summary>
    [PublicAPI]
    public bool CanTransmitMaterials(Entity<OreSiloComponent?> silo, EntityUid client)
    {
        if (!Resolve(silo, ref silo.Comp, false))
            return false;

        if (!_powerReceiver.IsPowered(silo.Owner))
            return false;

        if (_transform.GetGrid(client) != _transform.GetGrid(silo.Owner))
            return false;

        if (!_transform.InRange(silo.Owner, client, silo.Comp.Range))
            return false;

        return true;
    }
}
