// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Botany;
using Content.Server.Botany.Components;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects.Botany;
using Content.Shared.FixedPoint;
using Content.Shared.Random.Helpers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.EntityEffects.Effects.Botany;

public sealed partial class PlantMutateChemicalsEntityEffectSystem : EntityEffectSystem<PlantHolderComponent, PlantMutateChemicals>
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;

    protected override void Effect(Entity<PlantHolderComponent> entity, ref EntityEffectEvent<PlantMutateChemicals> args)
    {
        if (entity.Comp.Seed == null)
            return;

        var chemicals = entity.Comp.Seed.Chemicals;
        var randomChems = _proto.Index(args.Effect.RandomPickBotanyReagent);

        // Add a random amount of a random chemical to this set of chemicals
        var (chemicalId, quantity) = randomChems.Pick(_random);
        var amount = FixedPoint2.Max(_random.NextFloat(0f, 1f) * quantity, FixedPoint2.Epsilon);
        var seedChemQuantity = new SeedChemQuantity();
        if (chemicals.ContainsKey(chemicalId))
        {
            seedChemQuantity.Min = chemicals[chemicalId].Min;
            seedChemQuantity.Max = FixedPoint2.Min(chemicals[chemicalId].Max + amount, 25);
        }
        else
        {
            //Set the minimum to a fifth of the quantity to give some level of bad luck protection
            seedChemQuantity.Min = FixedPoint2.Clamp(quantity / 5f, FixedPoint2.Epsilon, 1f);
            seedChemQuantity.Max = FixedPoint2.Min(seedChemQuantity.Min + amount, 25);
            seedChemQuantity.Inherent = false;
        }

        if (seedChemQuantity.Min > seedChemQuantity.Max)
            seedChemQuantity.Min = seedChemQuantity.Max;

        // Cap the total chemical volume in the seed at 100u, matching the SeedDna console limit.
        var otherMax = 0f;
        foreach (var (key, chem) in chemicals)
        {
            if (key != chemicalId)
                otherMax += (float) chem.Max;
        }

        var allowedMax = MathF.Max(0f, 100f - otherMax);
        if (seedChemQuantity.Max > allowedMax)
            seedChemQuantity.Max = allowedMax;
        if (seedChemQuantity.Min > seedChemQuantity.Max)
            seedChemQuantity.Min = seedChemQuantity.Max;
        if (seedChemQuantity.Max <= 0)
            return;

        var potencyDivisor = 100f / (float) seedChemQuantity.Max;
        seedChemQuantity.PotencyDivisor = potencyDivisor;
        chemicals[chemicalId] = seedChemQuantity;
    }
}
