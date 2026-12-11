// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0


using Content.Shared._Mini.Ranching.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.NPC.Systems;
using Robust.Shared.Random;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Special chicken mechanics: glass chicken mirroring food, stone chicken plating,
/// raptor taming and loot spawned on death.
/// </summary>
public sealed partial class RanchingSpecialsSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlateableChickenComponent, InteractUsingEvent>(OnPlateAttempt);
        SubscribeLocalEvent<TameableComponent, InteractHandEvent>(OnTameAttempt);
        SubscribeLocalEvent<PlateableChickenComponent, MapInitEvent>(OnPlateableInit);
        SubscribeLocalEvent<SpawnEntitiesOnDeathComponent, MobStateChangedEvent>(OnMobDied);
    }

    private void OnPlateableInit(Entity<PlateableChickenComponent> ent, ref MapInitEvent args)
    {
        // nothing yet, placeholder for future ore-specific tweaks
    }

    private void OnPlateAttempt(Entity<PlateableChickenComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!TryComp<PlateableChickenOreComponent>(args.Used, out var ore))
            return;

        EntityManager.AddComponents(ent.Owner, ore.Components);
        QueueDel(args.Used);
        RemComp<PlateableChickenComponent>(ent.Owner);

        args.Handled = true;
    }

    private void OnTameAttempt(Entity<TameableComponent> ent, ref InteractHandEvent args)
    {
        if (args.User == ent.Owner)
            return;

        if (ent.Comp.PetsRequired == 0)
            ent.Comp.PetsRequired = _random.Next(ent.Comp.MinPetsRequired, ent.Comp.MaxPetsRequired + 1);

        ent.Comp.Pets++;

        if (ent.Comp.Pets < ent.Comp.PetsRequired)
            return;

        var factions = _factions;
        factions.ClearFactions(ent.Owner);
        factions.AddFaction(ent.Owner, ent.Comp.Faction);
        RemComp<TameableComponent>(ent.Owner);
    }

    private void OnMobDied(Entity<SpawnEntitiesOnDeathComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        var coords = Transform(ent.Owner).Coordinates;

        foreach (var proto in ent.Comp.Entities)
        {
            SpawnAtPosition(proto, coords);
        }

        if (ent.Comp.DeleteOnDeath)
            QueueDel(ent.Owner);
    }
}
