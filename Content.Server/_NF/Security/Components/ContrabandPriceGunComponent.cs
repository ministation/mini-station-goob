// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Store;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._NF.Security.Components;

/// <summary>
/// Contraband appraisal tool, reports the contraband turn-in value of an object.
/// </summary>
[RegisterComponent]
public sealed partial class ContrabandPriceGunComponent : Component
{
    /// <summary>
    /// The currency that scanned items will be checked for.
    /// </summary>
    [DataField]
    public ProtoId<CurrencyPrototype> Currency = "Doubloon";

    /// <summary>
    /// The prefix for localization strings to display.
    /// </summary>
    [DataField]
    public string LocStringPrefix = string.Empty;

    /// <summary>
    /// The sound that plays when the price gun appraises an object.
    /// </summary>
    [DataField]
    public SoundSpecifier AppraisalSound = new SoundPathSpecifier("/Audio/Items/appraiser.ogg");
}
