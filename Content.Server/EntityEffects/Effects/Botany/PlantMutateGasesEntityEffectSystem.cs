// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Botany.Components;
using Content.Shared.Atmos;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects.Botany;
using Robust.Shared.Random;

namespace Content.Server.EntityEffects.Effects.Botany;

public sealed partial class PlantMutateExudeGasesEntityEffectSystem : EntityEffectSystem<PlantHolderComponent, PlantMutateExudeGases>
{
    [Dependency] private readonly IRobustRandom _random = default!;

    // Only inert gases: priced gases (and plasma, which can be turned into tritium) would let botany mint money.
    private static readonly Gas[] AllowedGases =
    {
        Gas.Oxygen,
        Gas.Nitrogen,
        Gas.CarbonDioxide,
        Gas.WaterVapor,
    };

    protected override void Effect(Entity<PlantHolderComponent> entity, ref EntityEffectEvent<PlantMutateExudeGases> args)
    {
        if (entity.Comp.Seed == null)
            return;

        var gasses = entity.Comp.Seed.ExudeGasses;

        // Add a random amount of a random gas to this gas dictionary
        float amount = _random.NextFloat(args.Effect.MinValue, args.Effect.MaxValue);
        var gas = _random.Pick(AllowedGases);

        if (!gasses.TryAdd(gas, amount))
        {
            gasses[gas] += amount;
        }
    }
}

public sealed partial class PlantMutateConsumeGasesEntityEffectSystem : EntityEffectSystem<PlantHolderComponent, PlantMutateConsumeGases>
{
    [Dependency] private readonly IRobustRandom _random = default!;

    private static readonly Gas[] AllowedGases =
    {
        Gas.Oxygen,
        Gas.Nitrogen,
        Gas.CarbonDioxide,
        Gas.WaterVapor,
    };

    protected override void Effect(Entity<PlantHolderComponent> entity, ref EntityEffectEvent<PlantMutateConsumeGases> args)
    {
        if (entity.Comp.Seed == null)
            return;

        var gasses = entity.Comp.Seed.ConsumeGasses;

        // Add a random amount of a random gas to this gas dictionary
        var amount = _random.NextFloat(args.Effect.MinValue, args.Effect.MaxValue);
        var gas = _random.Pick(AllowedGases);

        if (!gasses.TryAdd(gas, amount))
        {
            gasses[gas] += amount;
        }
    }
}
