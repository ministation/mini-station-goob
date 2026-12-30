// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Server.Power.EntitySystems;
using Content.Shared.Construction;
using Content.Shared.Destructible;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Shuttles.Components;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Shuttles.Systems;

/// <summary>
/// Turns ship weapon blueprint boards and stored materials into flatpacks.
/// </summary>
public sealed class ShipWeaponFabricatorSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly UserInterfaceSystem _uiSys = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShipWeaponFabricatorComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<ShipWeaponFabricatorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ShipWeaponFabricatorComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ShipWeaponFabricatorComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<ShipWeaponFabricatorComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<ShipWeaponFabricatorComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<ShipWeaponFabricatorComponent, MachineDeconstructedEvent>(OnDeconstructed);
        SubscribeLocalEvent<ShipWeaponFabricatorComponent, DestructionEventArgs>(OnDestroyed);
        SubscribeLocalEvent<ShipWeaponFabricatorComponent, BeforeActivatableUIOpenEvent>(OnBeforeUiOpen);
        SubscribeLocalEvent<ShipWeaponFabricatorComponent, ShipWeaponFabricatorEjectMessage>(OnEjectMessage);
    }

    private void OnInit(EntityUid uid, ShipWeaponFabricatorComponent comp, ComponentInit args)
    {
        comp.BoardContainer = _container.EnsureContainer<Container>(uid, ShipWeaponFabricatorComponent.BoardContainerId);
    }

    private void OnMapInit(Entity<ShipWeaponFabricatorComponent> ent, ref MapInitEvent args)
    {
        _appearance.SetData(ent.Owner, ShipWeaponFabricatorVisuals.Fabricating, false);
    }

    private void OnInteractUsing(Entity<ShipWeaponFabricatorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<ShipWeaponBlueprintComponent>(args.Used))
            return;

        args.Handled = true;

        if (ent.Comp.BoardContainer.ContainedEntities.Count > 0)
        {
            _popup.PopupEntity(Loc.GetString("ship-weapon-fabricator-board-occupied"), ent, args.User);
            return;
        }

        if (!_container.Insert(args.Used, ent.Comp.BoardContainer))
            return;

        _popup.PopupEntity(Loc.GetString("ship-weapon-fabricator-board-inserted", ("name", Name(args.Used))), ent, args.User);
        UpdateUiState(ent.Owner, ent.Comp);
    }

    private void OnGetVerbs(Entity<ShipWeaponFabricatorComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null ||
            ent.Comp.BoardContainer.ContainedEntities.Count == 0)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("ship-weapon-fabricator-eject"),
            Category = VerbCategory.Eject,
            Priority = 1,
            Act = () => TryEjectBlueprint(ent.Owner, user),
        });
    }

    private void OnExamined(Entity<ShipWeaponFabricatorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        using (args.PushGroup(nameof(ShipWeaponFabricatorComponent)))
        {
            if (!TryGetBlueprint(ent.Owner, out var board, out var blueprint))
            {
                args.PushMarkup(Loc.GetString("ship-weapon-fabricator-examine-no-board"));
                return;
            }

            args.PushMarkup(Loc.GetString("ship-weapon-fabricator-examine-board", ("name", Name(board.Value))));

            if (ent.Comp.Fabricating)
            {
                var seconds = (int) Math.Ceiling(Math.Max(0, (ent.Comp.FabricationEndTime - _timing.CurTime).TotalSeconds));
                args.PushMarkup(Loc.GetString("ship-weapon-fabricator-examine-fabricating", ("seconds", Math.Max(1, seconds))));
            }
            else if (!this.IsPowered(ent.Owner, EntityManager))
            {
                args.PushMarkup(Loc.GetString("ship-weapon-fabricator-examine-unpowered"));
            }

            TryComp<MaterialStorageComponent>(ent.Owner, out var storage);
            foreach (var (material, amount) in blueprint.Materials)
            {
                var have = _materialStorage.GetMaterialAmount(ent.Owner, material.Id, storage);
                args.PushMarkup(Loc.GetString("ship-weapon-fabricator-examine-material",
                    ("material", Loc.GetString(_prototype.Index(material).Name)),
                    ("have", have),
                    ("need", amount)));
            }
        }
    }

    private void OnPowerChanged(Entity<ShipWeaponFabricatorComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered && ent.Comp.Fabricating)
        {
            CancelFabrication(ent);
            return;
        }

        UpdateUiState(ent.Owner, ent.Comp);
    }

    private void OnDeconstructed(Entity<ShipWeaponFabricatorComponent> ent, ref MachineDeconstructedEvent args)
    {
        DropBlueprint(ent);
    }

    private void OnDestroyed(Entity<ShipWeaponFabricatorComponent> ent, ref DestructionEventArgs args)
    {
        DropBlueprint(ent);
    }

    private void OnBeforeUiOpen(EntityUid uid, ShipWeaponFabricatorComponent comp, BeforeActivatableUIOpenEvent args)
    {
        UpdateUiState(uid, comp);
    }

    private void OnEjectMessage(Entity<ShipWeaponFabricatorComponent> ent, ref ShipWeaponFabricatorEjectMessage args)
    {
        if (!args.Actor.Valid || !TryComp<HandsComponent>(args.Actor, out _))
            return;

        TryEjectBlueprint(ent.Owner, args.Actor);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ShipWeaponFabricatorComponent, MaterialStorageComponent>();
        while (query.MoveNext(out var uid, out var fabricator, out var storage))
        {
            var ent = new Entity<ShipWeaponFabricatorComponent>(uid, fabricator);
            if (fabricator.Fabricating)
            {
                if (!this.IsPowered(uid, EntityManager))
                {
                    CancelFabrication(ent);
                    continue;
                }

                if (_timing.CurTime >= fabricator.FabricationEndTime)
                    FinishFabrication(ent, storage);

                continue;
            }

            if (this.IsPowered(uid, EntityManager))
                TryStartFabrication(ent, storage);
        }
    }

    private void TryStartFabrication(Entity<ShipWeaponFabricatorComponent> ent, MaterialStorageComponent storage)
    {
        if (!TryGetBlueprint(ent.Owner, out _, out var blueprint) ||
            !HasMaterials(ent.Owner, blueprint, storage))
            return;

        ent.Comp.Fabricating = true;
        ent.Comp.FabricationDuration = blueprint.FabricationTime;
        ent.Comp.FabricationEndTime = _timing.CurTime + TimeSpan.FromSeconds(blueprint.FabricationTime);
        Dirty(ent);
        _appearance.SetData(ent.Owner, ShipWeaponFabricatorVisuals.Fabricating, true);
        UpdateUiState(ent.Owner, ent.Comp);
    }

    private void FinishFabrication(Entity<ShipWeaponFabricatorComponent> ent, MaterialStorageComponent storage)
    {
        if (!TryGetBlueprint(ent.Owner, out var board, out var blueprint))
        {
            CancelFabrication(ent);
            return;
        }

        var cost = new Dictionary<ProtoId<MaterialPrototype>, int>(blueprint.Materials.Count);
        foreach (var (material, amount) in blueprint.Materials)
            cost[material] = -amount;

        if (!_materialStorage.TryChangeMaterialAmount(new Entity<MaterialStorageComponent?>(ent.Owner, storage), cost))
        {
            CancelFabrication(ent);
            return;
        }

        ResetFabrication(ent);

        _container.Remove(board.Value, ent.Comp.BoardContainer, reparent: false, force: true);
        QueueDel(board.Value);
        Spawn(blueprint.Flatpack, Transform(ent.Owner).Coordinates);
        UpdateUiState(ent.Owner, ent.Comp);
    }

    private void CancelFabrication(Entity<ShipWeaponFabricatorComponent> ent)
    {
        if (!ent.Comp.Fabricating)
            return;

        ResetFabrication(ent);
        UpdateUiState(ent.Owner, ent.Comp);
    }

    private void ResetFabrication(Entity<ShipWeaponFabricatorComponent> ent)
    {
        ent.Comp.Fabricating = false;
        ent.Comp.FabricationEndTime = default;
        ent.Comp.FabricationDuration = 0f;
        Dirty(ent);
        _appearance.SetData(ent.Owner, ShipWeaponFabricatorVisuals.Fabricating, false);
    }

    private void TryEjectBlueprint(EntityUid uid, EntityUid user)
    {
        if (!TryComp<ShipWeaponFabricatorComponent>(uid, out var comp))
            return;

        if (comp.Fabricating)
        {
            _popup.PopupEntity(Loc.GetString("ship-weapon-fabricator-busy"), uid, user);
            return;
        }

        if (comp.BoardContainer.ContainedEntities.Count == 0)
            return;

        var board = comp.BoardContainer.ContainedEntities[0];
        if (!_container.Remove(board, comp.BoardContainer))
            return;

        _hands.PickupOrDrop(user, board, checkActionBlocker: false);
        _popup.PopupEntity(Loc.GetString("ship-weapon-fabricator-board-ejected", ("name", Name(board))), uid, user);
        UpdateUiState(uid, comp);
    }

    private void DropBlueprint(Entity<ShipWeaponFabricatorComponent> ent)
    {
        if (ent.Comp.BoardContainer.ContainedEntities.Count == 0)
            return;

        _container.EmptyContainer(ent.Comp.BoardContainer, true, Transform(ent.Owner).Coordinates);
    }

    private void UpdateUiState(EntityUid uid, ShipWeaponFabricatorComponent comp)
    {
        EntProtoId? blueprintId = null;
        if (TryGetBlueprint(uid, out var board, out _) &&
            MetaData(board.Value).EntityPrototype?.ID is { } id)
        {
            blueprintId = new EntProtoId(id);
        }

        var state = new ShipWeaponFabricatorBuiState(
            blueprintId,
            comp.Fabricating,
            comp.FabricationEndTime,
            this.IsPowered(uid, EntityManager));
        _uiSys.SetUiState(uid, ShipWeaponFabricatorUiKey.Key, state);
    }

    private bool TryGetBlueprint(EntityUid uid,
        [NotNullWhen(true)] out EntityUid? board,
        [NotNullWhen(true)] out ShipWeaponBlueprintComponent? blueprint)
    {
        board = null;
        blueprint = null;

        if (!TryComp<ShipWeaponFabricatorComponent>(uid, out var fabricator) ||
            fabricator.BoardContainer.ContainedEntities.Count == 0)
            return false;

        var boardUid = fabricator.BoardContainer.ContainedEntities[0];
        board = boardUid;
        return TryComp(boardUid, out blueprint);
    }

    private bool HasMaterials(EntityUid uid, ShipWeaponBlueprintComponent blueprint, MaterialStorageComponent? storage = null)
    {
        foreach (var (material, amount) in blueprint.Materials)
        {
            if (_materialStorage.GetMaterialAmount(uid, material.Id, storage) < amount)
                return false;
        }

        return true;
    }
}
