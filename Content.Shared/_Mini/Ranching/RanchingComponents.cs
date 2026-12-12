// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0


using Content.Shared.NPC.Prototypes;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Mini.Ranching.Components;

/// <summary>
/// Happiness of a ranch animal, ported from Trauma-Station ranching.
/// Stored directly on the component (server authoritative) instead of the heavier
/// internal-resources system so it does not need an alert prototype.
/// </summary>
[RegisterComponent]
public sealed partial class HappinessComponent : Component
{
    /// <summary>
    /// Current happiness value. Recipes require a minimum amount of it.
    /// </summary>
    [DataField]
    public float Value = 2f;

    [DataField]
    public float Max = 10f;

    /// <summary>
    /// Passively applied every second.
    /// </summary>
    [DataField]
    public float DecayPerSecond = -0.01f;

    [DataField]
    public float PetIncrease = 0.5f;

    [DataField]
    public float DamageDecrease = -1f;
}

/// <summary>
/// Food with any of these prototypes (or tags) makes the animal happier.
/// </summary>
[RegisterComponent]
public sealed partial class FavoriteFoodComponent : Component
{
    [DataField]
    public HashSet<ProtoId<TagPrototype>>? Tag;

    [DataField]
    public List<EntProtoId>? Food;

    [DataField]
    public int Amount = 30;
}

/// <summary>
/// Remembers which food the animal has eaten since the last time it ate, used to pick an egg recipe.
/// </summary>
[RegisterComponent]
public sealed partial class MostRecentlyEatenFoodTagsComponent : Component
{
    [DataField]
    public HashSet<ProtoId<TagPrototype>> Tag = new();

    [DataField]
    public HashSet<EntProtoId> Food = new();
}

/// <summary>
/// Animals become unhappy when too many of them are packed together.
/// </summary>
[RegisterComponent]
public sealed partial class UnhappyWhenCrowdedComponent : Component
{
    [DataField]
    public int MinEntities = 6;

    [DataField]
    public int Range = 3;

    [DataField]
    public float HappinessToDecrease = -0.5f;

    [DataField]
    public ProtoId<TagPrototype> Tag = "Chicken";

    [DataField]
    public TimeSpan UpdateFrequency = TimeSpan.FromSeconds(10);

    public TimeSpan NextUpdate;
}

/// <summary>
/// Lets a chicken lay eggs. Which egg is laid is decided by <see cref="EggRecipePrototype"/>.
/// </summary>
[RegisterComponent]
public sealed partial class RanchingEggLayerComponent : Component
{
    [DataField]
    public EntProtoId? EggSpawn;

    [DataField]
    public SoundSpecifier EggLaySound = new SoundPathSpecifier("/Audio/Effects/pop.ogg");

    [DataField]
    public float EggLayCooldownMin = 30f;

    [DataField]
    public float EggLayCooldownMax = 45f;

    public TimeSpan NextLay;
}

/// <summary>
/// Roosters with this component fertilize eggs they sit on.
/// </summary>
[RegisterComponent]
public sealed partial class EggFertilizerComponent : Component
{
    [DataField]
    public TimeSpan DoAfter = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Egg that will hatch instead of the default one, if <see cref="SpecialReplacementRequiredEgg"/> matches (or is null).
    /// </summary>
    [DataField]
    public EntProtoId? SpecialReplacement;

    [DataField]
    public EntProtoId? SpecialReplacementRequiredEgg;
}

/// <summary>
/// Marks an egg that can be sat on by a rooster.
/// </summary>
[RegisterComponent]
public sealed partial class EggFertilizationTargetComponent : Component;

/// <summary>
/// Replaces this entity with another one after a delay, used by eggs.
/// </summary>
[RegisterComponent]
public sealed partial class TimedReplaceComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Entity;

    [DataField]
    public TimeSpan Time = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Random extra time added on top of <see cref="Time"/>, so hatching takes Time..Time+TimeVariance.
    /// </summary>
    [DataField]
    public TimeSpan TimeVariance = TimeSpan.Zero;

    [DataField]
    public bool Active;

    [DataField]
    public TimeSpan SpawnTime;
}

public enum AnimalAgeState : byte
{
    Baby,
    Adult,
    Senior,
}

/// <summary>
/// Animals age up over time: chicks become adults, old animals die of old age.
/// </summary>
[RegisterComponent]
public sealed partial class AnimalAgeingComponent : Component
{
    [DataField]
    public int YearsOld;

    [DataField]
    public TimeSpan AgeTime = TimeSpan.FromSeconds(60);

    [DataField]
    public int AdultYear = 2;

    [DataField]
    public int SeniorYear = 6;

    [DataField]
    public int DeathYearMax = 10;

    [DataField]
    public int DeathYearMin = 7;

    [DataField]
    public int DeathYear = 10;

    [DataField]
    public AnimalAgeState State = AnimalAgeState.Baby;

    public TimeSpan NextAgeTime;
}

/// <summary>
/// What a chick turns into when it grows up. Picked randomly.
/// </summary>
[RegisterComponent]
public sealed partial class SpawnEntityOnAgeUpComponent : Component
{
    [DataField(required: true)]
    public List<EntProtoId> EntToSpawn = new();
}

/// <summary>
/// What an animal leaves behind when it dies of old age, depending on its happiness.
/// </summary>
[RegisterComponent]
public sealed partial class SpawnEntityOnOldAgeDeathComponent : Component
{
    [DataField]
    public EntProtoId? HappyDeathEnt;

    [DataField]
    public EntProtoId? SadDeathEnt;

    [DataField]
    public float HappinessRequired = 3f;

    [DataField]
    public float UnHappinessRequired;
}

/// <summary>
/// Glass chicken: mirrors any item it eats (spawns two copies of it).
/// </summary>
[RegisterComponent]
public sealed partial class ChickenChestComponent : Component;

/// <summary>
/// Stone chicken: can be plated with ores, absorbing their components.
/// </summary>
[RegisterComponent]
public sealed partial class PlateableChickenComponent : Component;

/// <summary>
/// Ore that can be fed to a <see cref="PlateableChickenComponent"/>.
/// </summary>
[RegisterComponent]
public sealed partial class PlateableChickenOreComponent : Component
{
    [DataField(required: true)]
    public ComponentRegistry Components = new();
}

/// <summary>
/// Animal changes its faction after being petted enough times.
/// </summary>
[RegisterComponent]
public sealed partial class TameableComponent : Component
{
    [DataField]
    public int MinPetsRequired = 5;

    [DataField]
    public int MaxPetsRequired = 10;

    [DataField]
    public int Pets;

    public int PetsRequired;

    [DataField]
    public ProtoId<NpcFactionPrototype> Faction = "ChickenTamed";
}

/// <summary>
/// Spawns entities on death, optionally deleting the animal.
/// </summary>
[RegisterComponent]
public sealed partial class SpawnEntitiesOnDeathComponent : Component
{
    [DataField]
    public List<EntProtoId> Entities = new();

    [DataField]
    public bool DeleteOnDeath;
}
