// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Dataset;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.Spy;

/// <summary>
/// Picks one localized roleplay objective entry and fills its placeholders.
/// The entry's message is used as the objective name and its Fluent .desc
/// attribute as the matching description.
/// </summary>
[RegisterComponent]
public sealed partial class RandomObjectiveComponent : Component
{
    /// <summary>
    /// Localized messages that define a complete objective. Each entry must
    /// have a <c>.desc</c> attribute for the objective description.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<LocalizedDatasetPrototype> Formats;

    /// <summary>
    /// Datasets used to fill the format's <c>{$partN}</c> placeholders.
    /// </summary>
    [DataField]
    public List<ProtoId<LocalizedDatasetPrototype>> Segments = new();

    /// <summary>
    /// Message id of the selected entry, used to avoid duplicates.
    /// </summary>
    [DataField]
    public string PickedFormat = string.Empty;
}
