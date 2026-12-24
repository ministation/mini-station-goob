// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Botany;
using Content.Server.Botany.Components;
using Content.Shared.ADT.SeedDna;
using Content.Shared.ADT.SeedDna.Components;
using Content.Shared.ADT.SeedDna.Systems;
using Content.Shared.Atmos;
using JetBrains.Annotations;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using System.Linq;

namespace Content.Server.ADT.SeedDna.Systems;

[UsedImplicitly]
public sealed class SeedDnaConsoleSystem : SharedSeedDnaConsoleSystem
{
    [Dependency] private readonly UserInterfaceSystem _userInterface = default!;

    private static readonly Gas[] AllowedGases =
    {
        Gas.Oxygen,
        Gas.Nitrogen,
        Gas.CarbonDioxide,
        Gas.WaterVapor,
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SeedDnaConsoleComponent, WriteToTargetSeedDataMessage>(OnWriteToTargetSeedDataMessage);

        SubscribeLocalEvent<SeedDnaConsoleComponent, ComponentStartup>(OnUpdateUserInterface);
        SubscribeLocalEvent<SeedDnaConsoleComponent, EntInsertedIntoContainerMessage>(OnUpdateUserInterface);
        SubscribeLocalEvent<SeedDnaConsoleComponent, EntRemovedFromContainerMessage>(OnUpdateUserInterface);
    }

    private void OnUpdateUserInterface(EntityUid uid, SeedDnaConsoleComponent component, EntityEventArgs args)
    {
        UpdateUserInterface(uid, component);
    }

    private void OnWriteToTargetSeedDataMessage(EntityUid uid, SeedDnaConsoleComponent component, WriteToTargetSeedDataMessage args)
    {
        if (args.SeedDataDto == null)
        {
            UpdateUserInterface(uid, component);
            return;
        }

        var seedData = component.SeedSlot.Item is { Valid: true } seedItem
            ? EntityManager.GetComponent<SeedComponent>(seedItem).Seed
            : null;
        var diskData = component.DnaDiskSlot.Item is { Valid: true } diskItem
            ? EntityManager.GetComponent<DnaDiskComponent>(diskItem).SeedData
            : null;

        var allowedChemicals = new HashSet<string>();
        if (seedData?.Chemicals != null)
            allowedChemicals.UnionWith(seedData.Chemicals.Keys);
        if (diskData?.Chemicals != null)
            allowedChemicals.UnionWith(diskData.Chemicals.Keys);

        var sanitizedDto = SanitizeSeedDataDto(args.SeedDataDto, allowedChemicals);

        if (args.Target == TargetSeedData.Seed && component.SeedSlot.Item is { Valid: true } targetSeed)
            RewriteSeedData(targetSeed, sanitizedDto);
        else if (args.Target == TargetSeedData.DnaDisk && component.DnaDiskSlot.Item is { Valid: true } targetDisk)
            RewriteDnaDiskData(targetDisk, sanitizedDto);

        UpdateUserInterface(uid, component);
    }

    private static SeedDataDto SanitizeSeedDataDto(SeedDataDto dto, HashSet<string> allowedChemicals)
    {
        return new SeedDataDto
        {
            ConsumeGasses = SanitizeGases(dto.ConsumeGasses),
            ExudeGasses = SanitizeGases(dto.ExudeGasses),
            NutrientConsumption = ClampFinite(dto.NutrientConsumption, 0f, 10f),
            WaterConsumption = ClampFinite(dto.WaterConsumption, 0f, 10f),
            IdealHeat = ClampFinite(dto.IdealHeat, 0f, 1000f),
            HeatTolerance = ClampFinite(dto.HeatTolerance, 0f, 100f),
            ToxinsTolerance = ClampFinite(dto.ToxinsTolerance, 0f, 100f),
            LowPressureTolerance = ClampFinite(dto.LowPressureTolerance, 0f, 1000f),
            HighPressureTolerance = ClampFinite(dto.HighPressureTolerance, 0f, 1000f),
            PestTolerance = ClampFinite(dto.PestTolerance, 0f, 100f),
            WeedTolerance = ClampFinite(dto.WeedTolerance, 0f, 100f),
            Endurance = ClampFinite(dto.Endurance, 1f, 500f),
            Yield = dto.Yield is { } yieldValue ? Math.Clamp(yieldValue, 0, 10) : null,
            Lifespan = ClampFinite(dto.Lifespan, 1f, 200f),
            Maturation = ClampFinite(dto.Maturation, 1f, 100f),
            Production = ClampFinite(dto.Production, 1f, 100f),
            HarvestRepeat = dto.HarvestRepeat is { } repeat && (byte) repeat <= 2 ? repeat : null,
            Potency = ClampFinite(dto.Potency, 0f, 100f),
            Seedless = dto.Seedless,
            Viable = dto.Viable,
            Ligneous = dto.Ligneous,
            CanScream = dto.CanScream,
            Chemicals = SanitizeChemicals(dto.Chemicals, allowedChemicals),
        };
    }

    private static float? ClampFinite(float? value, float min, float max)
    {
        if (value is not { } v || float.IsNaN(v) || float.IsInfinity(v))
            return null;

        return Math.Clamp(v, min, max);
    }

    private static Dictionary<Gas, float>? SanitizeGases(Dictionary<Gas, float>? source)
    {
        if (source == null)
            return null;

        var result = new Dictionary<Gas, float>();
        foreach (var (gas, amount) in source)
        {
            if (!AllowedGases.Contains(gas))
                continue;
            if (float.IsNaN(amount) || float.IsInfinity(amount))
                continue;

            var clamped = Math.Clamp(amount, 0f, 0.5f);
            if (clamped <= 0f)
                continue;

            result[gas] = clamped;
        }

        // Reject the whole update instead of wiping existing gases when the DTO only contains disallowed entries.
        if (result.Count == 0 && source.Count > 0)
            return null;

        return result;
    }

    private static Dictionary<string, SeedChemQuantityDto>? SanitizeChemicals(
        Dictionary<string, SeedChemQuantityDto>? source,
        HashSet<string> allowedChemicals)
    {
        if (source == null)
            return null;

        var result = new Dictionary<string, SeedChemQuantityDto>();
        var remainingVolume = 100;

        foreach (var (key, value) in source)
        {
            if (!allowedChemicals.Contains(key))
                continue;

            var min = Math.Clamp(value.Min, 0, 25);
            var max = Math.Clamp(value.Max, 0, 25);
            max = Math.Min(max, remainingVolume);
            if (max <= 0)
                continue;
            if (min > max)
                min = max;

            result[key] = new SeedChemQuantityDto
            {
                Min = min,
                Max = max,
                PotencyDivisor = Math.Clamp(value.PotencyDivisor, 1, 1000),
                Inherent = value.Inherent,
            };
            remainingVolume -= max;
        }

        // Reject the whole update instead of wiping existing chemicals when the DTO only contains disallowed entries.
        if (result.Count == 0 && source.Count > 0)
            return null;

        return result;
    }

    private void UpdateUserInterface(EntityUid uid, SeedDnaConsoleComponent component)
    {
        if (!component.Initialized)
            return;

        var (seedPresent, seedName, seedData) = ProcessSeedSlot(component);
        var (dnaDiskPresent, dnaDiskName, dnaDiskData) = ProcessDiskSlot(component);

        var newState = new SeedDnaConsoleBoundUserInterfaceState(
            seedPresent,
            seedName,
            seedData,
            dnaDiskPresent,
            dnaDiskName,
            dnaDiskData
        );
        _userInterface.SetUiState(uid, SeedDnaConsoleUiKey.Key, newState);
    }

    private (bool, string, SeedDataDto?) ProcessSeedSlot(SeedDnaConsoleComponent component)
    {
        return component.SeedSlot.Item is not { Valid: true } seedItem
            ? (false, string.Empty, null)
            : (true, EntityManager.GetComponent<MetaDataComponent>(seedItem).EntityName, ExtractSeedData(seedItem));
    }

    private void RewriteSeedData(EntityUid seed, SeedDataDto seedDataDto)
    {
        var seedComponent = EntityManager.GetComponent<SeedComponent>(seed);
        var originalSeedData = seedComponent.Seed;
        if (originalSeedData == null)
            return;

        // Clone the original seed to preserve appearance data like PlantRsi
        var seedData = originalSeedData.Clone();
        seedComponent.Seed = seedData;

        //@formatter:off
        if (seedDataDto.ConsumeGasses != null) seedData.ConsumeGasses = seedDataDto.ConsumeGasses;
        if (seedDataDto.ExudeGasses != null) seedData.ExudeGasses = seedDataDto.ExudeGasses;
        if (seedDataDto.NutrientConsumption != null) seedData.NutrientConsumption = seedDataDto.NutrientConsumption.Value;
        if (seedDataDto.WaterConsumption != null) seedData.WaterConsumption = seedDataDto.WaterConsumption.Value;
        if (seedDataDto.IdealHeat != null) seedData.IdealHeat = seedDataDto.IdealHeat.Value;
        if (seedDataDto.HeatTolerance != null) seedData.HeatTolerance = seedDataDto.HeatTolerance.Value;
        if (seedDataDto.ToxinsTolerance != null) seedData.ToxinsTolerance = seedDataDto.ToxinsTolerance.Value;
        if (seedDataDto.LowPressureTolerance != null) seedData.LowPressureTolerance = seedDataDto.LowPressureTolerance.Value;
        if (seedDataDto.HighPressureTolerance != null) seedData.HighPressureTolerance = seedDataDto.HighPressureTolerance.Value;
        if (seedDataDto.PestTolerance != null) seedData.PestTolerance = seedDataDto.PestTolerance.Value;
        if (seedDataDto.WeedTolerance != null) seedData.WeedTolerance = seedDataDto.WeedTolerance.Value;
        if (seedDataDto.Endurance != null) seedData.Endurance = seedDataDto.Endurance.Value;
        if (seedDataDto.Yield != null) seedData.Yield = seedDataDto.Yield.Value;
        if (seedDataDto.Lifespan != null) seedData.Lifespan = seedDataDto.Lifespan.Value;
        if (seedDataDto.Maturation != null) seedData.Maturation = seedDataDto.Maturation.Value;
        if (seedDataDto.Production != null) seedData.Production = seedDataDto.Production.Value;
        if (seedDataDto.HarvestRepeat != null) seedData.HarvestRepeat = (HarvestType)(byte)seedDataDto.HarvestRepeat.Value;
        if (seedDataDto.Potency != null) seedData.Potency = seedDataDto.Potency.Value;
        if (seedDataDto.Seedless != null) seedData.Seedless = seedDataDto.Seedless.Value;
        if (seedDataDto.Viable != null) seedData.Viable = seedDataDto.Viable.Value;
        if (seedDataDto.Ligneous != null) seedData.Ligneous = seedDataDto.Ligneous.Value;
        if (seedDataDto.CanScream != null) seedData.CanScream = seedDataDto.CanScream.Value;
        //@formatter:on

        if (seedDataDto.Chemicals != null)
        {
            // Clear old chemicals first
            seedData.Chemicals.Clear();

            // Add new chemicals in order, removing older ones if total exceeds 100u
            const float MaxProduceVolume = 100f;
            float currentVolume = 0f;

            foreach (var (key, value) in seedDataDto.Chemicals)
            {
                var seedChemQuantity = new SeedChemQuantity
                {
                    Min = (Content.Shared.FixedPoint.FixedPoint2)value.Min,
                    Max = (Content.Shared.FixedPoint.FixedPoint2)value.Max,
                    PotencyDivisor = value.PotencyDivisor,
                    Inherent = value.Inherent,
                };

                float chemVolume = value.Max;

                // Check if adding this chemical would exceed the limit
                if (currentVolume + chemVolume > MaxProduceVolume)
                {
                    // Calculate how much volume needs to be freed
                    float volumeNeeded = currentVolume + chemVolume - MaxProduceVolume;

                    // Remove the oldest chemicals to make room for the new one
                    var chemicalKeys = seedData.Chemicals.Keys.ToList();
                    int keyIndex = 0;
                    while (volumeNeeded > 0 && keyIndex < chemicalKeys.Count)
                    {
                        var oldKey = chemicalKeys[keyIndex];
                        var oldChem = seedData.Chemicals[oldKey];
                        float chemMax = (float)oldChem.Max;

                        currentVolume -= chemMax;
                        volumeNeeded -= chemMax;
                        seedData.Chemicals.Remove(oldKey);

                        keyIndex++;
                    }
                }

                seedData.Chemicals[key] = seedChemQuantity;
                currentVolume += chemVolume;
            }
        }
    }

    private void RewriteDnaDiskData(EntityUid dnaDisk, SeedDataDto dnaDiskDataDto)
    {
        EntityManager.GetComponent<DnaDiskComponent>(dnaDisk).SeedData = dnaDiskDataDto;
    }

    private SeedDataDto? ExtractSeedData(EntityUid seed)
    {
        var seedData = EntityManager.GetComponent<SeedComponent>(seed).Seed;
        if (seedData == null)
            return null;

        var seedDataDto = new SeedDataDto
        {
            ConsumeGasses = seedData.ConsumeGasses,
            ExudeGasses = seedData.ExudeGasses,
            NutrientConsumption = seedData.NutrientConsumption,
            WaterConsumption = seedData.WaterConsumption,
            IdealHeat = seedData.IdealHeat,
            HeatTolerance = seedData.HeatTolerance,
            ToxinsTolerance = seedData.ToxinsTolerance,
            LowPressureTolerance = seedData.LowPressureTolerance,
            HighPressureTolerance = seedData.HighPressureTolerance,
            PestTolerance = seedData.PestTolerance,
            WeedTolerance = seedData.WeedTolerance,
            Endurance = seedData.Endurance,
            Yield = seedData.Yield,
            Lifespan = seedData.Lifespan,
            Maturation = seedData.Maturation,
            Production = seedData.Production,
            HarvestRepeat = (SharedHarvestTypeDto)(byte)seedData.HarvestRepeat,
            Potency = seedData.Potency,
            Seedless = seedData.Seedless,
            Viable = seedData.Viable,
            Ligneous = seedData.Ligneous,
            CanScream = seedData.CanScream,
        };

        seedDataDto.Chemicals = new Dictionary<string, SeedChemQuantityDto>();
        foreach (var (key, value) in seedData.Chemicals)
        {
            var dto = new SeedChemQuantityDto
            {
                Min = (int)value.Min,
                Max = (int)value.Max,
                PotencyDivisor = (int)value.PotencyDivisor,
                Inherent = value.Inherent,
            };
            seedDataDto.Chemicals[key] = dto;
        }

        return seedDataDto;
    }

    private (bool, string, SeedDataDto?) ProcessDiskSlot(SeedDnaConsoleComponent component)
    {
        return component.DnaDiskSlot.Item is not { Valid: true } diskItem
            ? (false, string.Empty, null)
            : (true, EntityManager.GetComponent<MetaDataComponent>(diskItem).EntityName, ExtractDiskData(diskItem));
    }

    private SeedDataDto? ExtractDiskData(EntityUid dnaDisk)
    {
        return EntityManager.GetComponent<DnaDiskComponent>(dnaDisk).SeedData;
    }
}
