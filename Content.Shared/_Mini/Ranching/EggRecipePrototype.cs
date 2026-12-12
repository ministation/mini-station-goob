// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0


using Content.Shared.Chemistry.Reagent;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._Mini.Ranching;

/// <summary>
/// A ranching egg path. A hen checks every recipe before laying an egg and picks the first one that matches,
/// sorted the same way the Trauma-Station original did it:
/// reagent requirements first, then food requirements, then weight, then happiness.
/// </summary>
[Prototype]
public sealed partial class EggRecipePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Egg entity that is laid.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Egg;

    /// <summary>
    /// Hens that can lay this egg.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> RequiredChicken = new();

    /// <summary>
    /// Minimum happiness required to lay this egg.
    /// </summary>
    [DataField]
    public float HappinessRequired = 1.5f;

    /// <summary>
    /// Higher weight wins over lower weight recipes with the same requirements.
    /// </summary>
    [DataField]
    public int Weight;

    /// <summary>
    /// Food tags the hen has to have eaten to lay this egg.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<TagPrototype>>? FoodTagsRequired;

    /// <summary>
    /// Concrete food prototypes the hen has to have eaten to lay this egg.
    /// Preferred over <see cref="FoodTagsRequired"/> so recipes can point at real in-game items.
    /// </summary>
    [DataField]
    public List<EntProtoId>? FoodRequired;

    /// <summary>
    /// Reagents that have to be in the hen's bloodstream.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, float>? ReagentsRequired;

    /// <summary>
    /// Hens that do not need the food requirement, they lay this egg by default.
    /// </summary>
    [DataField]
    public List<EntProtoId>? NoSpecialFoodRequiredChickens;

    /// <summary>
    /// Per-hen happiness override.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, float>? ChickensRequireDifferentHappiness;
}
