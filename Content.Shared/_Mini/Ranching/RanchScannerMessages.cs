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
    string food,
    string egg,
    int years,
    string stage,
    int nextLay,
    List<string> evolutions) : BoundUserInterfaceState
{
    public readonly NetEntity Target = target;
    public readonly string Name = name;
    public readonly string Breed = breed;
    public readonly bool Alive = alive;
    public readonly float Happiness = happiness;
    public readonly float HappinessMax = happinessMax;

    /// <summary>
    /// Localized name of the last meal, empty if it ate nothing.
    /// </summary>
    public readonly string Food = food;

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
    /// Ready to display "evolution" lines: "brown hen вЂ” tomato".
    /// </summary>
    public readonly List<string> Evolutions = evolutions;
}
