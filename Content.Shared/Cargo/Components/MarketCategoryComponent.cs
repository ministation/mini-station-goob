// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared.Cargo.Components;

/// <summary>
/// Market commodity group used by <c>MarketPriceSystem</c> for periodic sale price swings.
/// </summary>
public enum MarketCategory : byte
{
    Ore,
    Botany,
    Xenobiology,
    Gases,
}

[RegisterComponent]
public sealed partial class MarketCategoryComponent : Component
{
    [DataField(required: true)]
    public MarketCategory Category;
}
