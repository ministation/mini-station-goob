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
        { "FoodTomato", "#EC914F" },
        { "FoodApple", "#ABE952" },
        { "FoodGoldenApple", "#DEA25D" },
        { "FoodAmbrosiaDeus", "#3DDAFE" },
        { "FoodCorn", "#E6E655" },
        { "FoodPeaPod", "#A0D566" },
        { "FoodBanana", "#CFB66C" },
        { "FoodEggplant", "#C07CBF" },
        { "FoodChiliPepper", "#E0645B" },
        { "FoodChillyPepper", "#76A8C5" },
        { "FoodWorldPeas", "#7CC09A" },
        { "Sugarcane", "#D5D067" },
        { "FoodMimana", "#BEC07C" },
        { "FoodWatermelon", "#A3CD6E" },
        { "FoodFlyAmanita", "#C87573" },
        { "WheatBushel", "#E4C357" },
        { "RiceBushel", "#BCC675" },
        { "FoodMeatFish", "#FF8F8F" },
        { "FoodMeatLizard", "#AAC17A" },
        { "FoodMeatPlant", "#C0B77C" },
    };
}
