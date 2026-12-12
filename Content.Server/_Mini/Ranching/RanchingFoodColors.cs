// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Dominant sprite colours of chicken food, used by the ranch scanner to colour food names.
/// Generated from the actual sprites; unknown food falls back to <see cref="Fallback"/>."
/// </summary>
public static class RanchingFoodColors
{
    public const string Fallback = "#E8C060";

    public static readonly Dictionary<string, string> Colors = new()
    {
        { "FoodTomato", "#F1AE7D" },
        { "FoodApple", "#C1EF7F" },
        { "FoodGoldenApple", "#E9BB85" },
        { "FoodAmbrosiaDeus", "#70E3FE" },
        { "FoodCorn", "#ECEC82" },
        { "FoodPeaPod", "#B9E985" },
        { "FoodBanana", "#E9CF85" },
        { "FoodEggplant", "#E985E8" },
        { "FoodChiliPepper", "#E98C85" },
        { "FoodChillyPepper", "#85C5E9" },
        { "FoodWorldPeas", "#85E9B2" },
        { "Sugarcane", "#E9E585" },
        { "FoodMimana", "#E7E985" },
        { "FoodWatermelon", "#BCE985" },
        { "FoodFlyAmanita", "#E98785" },
        { "WheatBushel", "#EBD283" },
        { "RiceBushel", "#DCE985" },
        { "FoodMeatFish", "#FF8F8F" },
        { "FoodMeatLizard", "#C8E985" },
        { "FoodMeatPlant", "#E9DC85" },
    };
}
