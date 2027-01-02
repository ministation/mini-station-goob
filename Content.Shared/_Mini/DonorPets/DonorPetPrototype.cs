// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Shared._Mini.DonorPets;

/// <summary>
/// A pet a donor can pick in the lobby. Tied to a sponsor tier.
/// </summary>
[Prototype("donorPet")]
public sealed partial class DonorPetPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Entity spawned next to the owner when the round starts.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Pet;

    /// <summary>
    /// Minimum donor level needed to pick this pet. Donor levels are 1 to 5.
    /// </summary>
    [DataField]
    public int Tier = 1;

    /// <summary>
    /// Loc key for the card and preview name.
    /// </summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// Loc key for the card and preview description.
    /// </summary>
    [DataField]
    public LocId Description = "donor-pet-description-none";

    /// <summary>
    /// Lower values are shown first.
    /// </summary>
    [DataField]
    public int Order;
}
