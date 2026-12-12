// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Audio;

namespace Content.Shared._Mini.Ranching.Components;

/// <summary>
/// This is used for ranching egg laying
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class RanchingEggLayerComponent : Component
{
    /// <summary>
    /// The item that gets laid/spawned.
    /// </summary>
    [DataField]
    public EntProtoId? EggSpawn;

    [DataField]
    public SoundSpecifier EggLaySound = new SoundPathSpecifier("/Audio/Effects/pop.ogg");

    /// <summary>
    /// Minimum cooldown used for the egg laying.
    /// </summary>
    [DataField]
    public float EggLayCooldownMin = 40f;

    /// <summary>
    /// Maximum cooldown used for the egg laying.
    /// </summary>
    [DataField]
    public float EggLayCooldownMax = 60f;

    /// <summary>
    /// The amount of nutrient hunger used to lay an egg.
    /// </summary>
    [DataField]
    public float HungerUsage = 5f;

    /// <summary>
    /// Food level needed to lay eggs.
    /// </summary>
    [DataField]
    public float HungerThreshold = 25f;

    /// <summary>
    /// When to next try to lay an egg.
    /// </summary>
    [DataField, AutoPausedField]
    public TimeSpan NextGrowth = TimeSpan.Zero;

    [DataField]
    public string Solution = "bloodstream";
}
