// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.CoinShop;

[Serializable, NetSerializable]
public sealed class CoinShopOpenRequestEvent : EntityEventArgs
{
}

[Serializable, NetSerializable]
public sealed class CoinShopStateEvent(
    int balance,
    List<CoinShopGhostEntry> ghosts,
    string? selectedGhost) : EntityEventArgs
{
    public int Balance { get; } = balance;
    public List<CoinShopGhostEntry> Ghosts { get; } = ghosts;
    public string? SelectedGhost { get; } = selectedGhost;
}

/// <summary>A ghost theme from the CustomGhost catalog, purchasable with coins.</summary>
[Serializable, NetSerializable]
public sealed class CoinShopGhostEntry(
    string id,
    string name,
    string description,
    int price,
    bool owned,
    bool selected,
    string iconRsiPath)
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string Description { get; } = description;
    public int Price { get; } = price;
    public bool Owned { get; } = owned;
    public bool Selected { get; } = selected;
    public string IconRsiPath { get; } = iconRsiPath;
}

[Serializable, NetSerializable]
public sealed class CoinShopBuyGhostRequestEvent(string themeId) : EntityEventArgs
{
    public string ThemeId { get; } = themeId;
}

[Serializable, NetSerializable]
public sealed class CoinShopSelectGhostRequestEvent(string? themeId) : EntityEventArgs
{
    public string? ThemeId { get; } = themeId;
}
