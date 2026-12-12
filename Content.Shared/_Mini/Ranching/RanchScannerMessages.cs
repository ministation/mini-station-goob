// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.Ranching;

[Serializable, NetSerializable]
public enum RanchScannerUiKey : byte
{
    Key,
}

/// <summary>
/// Everything the ranch scanner window shows about a chicken.
/// </summary>
[Serializable, NetSerializable]
public sealed class RanchScannerState(
    NetEntity target,
    string name,
    string breed,
    bool alive,
    float happiness,
    float happinessMax,
    List<string> foodNames,
    List<string> foodColors,
    string egg,
    int years,
    string stage,
    int nextLay,
    List<string> evolutionTargets,
    List<string> evolutionNeeds) : BoundUserInterfaceState
{
    public readonly NetEntity Target = target;
    public readonly string Name = name;
    public readonly string Breed = breed;
    public readonly bool Alive = alive;
    public readonly float Happiness = happiness;
    public readonly float HappinessMax = happinessMax;

    /// <summary>
    /// Localized names of the last meal, empty if it ate nothing.
    /// </summary>
    public readonly List<string> FoodNames = foodNames;

    /// <summary>
    /// Colours taken from the food sprites, one per entry of <see cref="FoodNames"/>.
    /// </summary>
    public readonly List<string> FoodColors = foodColors;

    /// <summary>
    /// Localized name of the next egg, empty if it will not lay anything.
    /// </summary>
    public readonly string Egg = egg;

    public readonly int Years = years;
    public readonly string Stage = stage;

    /// <summary>
    /// Seconds until the next egg, -1 if the chicken does not lay eggs.
    /// </summary>
    public readonly int NextLay = nextLay;

    /// <summary>
    /// Evolution lines: what this chicken can turn into...
    /// </summary>
    public readonly List<string> EvolutionTargets = evolutionTargets;

    /// <summary>
    /// ...and what it needs for that (food name, egg name or "any egg").
    /// </summary>
    public readonly List<string> EvolutionNeeds = evolutionNeeds;
}
