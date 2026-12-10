// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._Mini.AntagTokens;
using Content.Server.Database;
using Content.Shared._Mini.CoinShop;
using Content.Server._Mini.CustomGhost;
using Content.Shared._Mini.CustomGhost;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Mini.CoinShop;

/// <summary>
/// Coin shop: cosmetic clothing, OOC nickname colors and a lootbox.
/// Ownership is stored in player_antag_token rows (keys "cosmetic:{id}", "ooc-color:{id}",
/// "ooc-color:{id}:selected" for the active color and "ooc-color-expire" for the shared term),
/// spending goes through AntagTokenSystem so the in-memory balance stays authoritative.
/// </summary>
public sealed class CoinShopSystem : EntitySystem
{
    public const int LootboxCost = CoinShopPricing.LootboxCost;
    private const int OocColorDays = 30;
    private const int DuplicateRefundPercent = 40;
    private const int DuplicateRefundMin = 10;
    private const string CosmeticKeyPrefix = "cosmetic:";
    private const string CosmeticSelectedSuffix = ":selected";
    private const string OocColorKeyPrefix = "ooc-color:";
    private const string OocColorSelectedSuffix = ":selected";
    private const string OocColorExpireKey = "ooc-color-expire";

    private static readonly int[] RarityWeights = [40, 35, 20, 5];

    [Dependency] private readonly AntagTokenSystem _antagTokens = default!;
    [Dependency] private readonly CustomGhostSystem _customGhost = default!;
    [Dependency] private readonly IServerDbManager _db = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly UserDbDataManager _userDb = default!;

    private readonly Dictionary<NetUserId, HashSet<string>> _ownedCosmetics = new();
    private readonly Dictionary<NetUserId, string?> _selectedCosmetics = new();
    private readonly Dictionary<NetUserId, HashSet<string>> _ownedOocColors = new();
    private readonly Dictionary<NetUserId, string?> _oocColorId = new();
    private readonly Dictionary<NetUserId, HashSet<string>> _ownedGhosts = new();
    private readonly Dictionary<NetUserId, string?> _selectedGhost = new();

    private const string GhostKeyPrefix = "ghost-theme:";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<CoinShopOpenRequestEvent>(OnOpen);
        SubscribeNetworkEvent<CoinShopBuyCosmeticRequestEvent>(OnBuyCosmetic);
        SubscribeNetworkEvent<CoinShopBuyOocColorRequestEvent>(OnBuyOocColor);
        SubscribeNetworkEvent<CoinShopSelectOocColorRequestEvent>(OnSelectOocColor);
        SubscribeNetworkEvent<CoinShopSelectCosmeticRequestEvent>(OnSelectCosmetic);
        SubscribeNetworkEvent<CoinShopLootboxRequestEvent>(OnLootbox);
        SubscribeNetworkEvent<CoinShopBuyGhostRequestEvent>(OnBuyGhost);
        SubscribeNetworkEvent<CoinShopSelectGhostRequestEvent>(OnSelectGhost);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);

        _userDb.AddOnLoadPlayer(LoadPlayerData);
        _userDb.AddOnPlayerDisconnect(OnDisconnect);
    }

    private async Task LoadPlayerData(ICommonSession player, CancellationToken cancel)
    {
        var tokens = await _db.GetPlayerAntagTokens(player.UserId.UserId, cancel);

        var owned = new HashSet<string>();
        string? selected = null;
        var ownedColors = new HashSet<string>();
        string? colorId = null;
        var expireDay = 0;
        var ownedGhosts = new HashSet<string>();
        string? selectedGhost = null;

        foreach (var token in tokens)
        {
            if (token.Amount <= 0)
                continue;

            if (token.TokenId.StartsWith(GhostKeyPrefix))
            {
                var ghostId = token.TokenId[GhostKeyPrefix.Length..];
                if (ghostId.EndsWith(":selected"))
                    selectedGhost = ghostId[..^":selected".Length];
                else
                    ownedGhosts.Add(ghostId);
                continue;
            }

            if (token.TokenId.StartsWith(CosmeticKeyPrefix))
            {
                var key = token.TokenId[CosmeticKeyPrefix.Length..];
                if (key.EndsWith(CosmeticSelectedSuffix))
                    selected = key[..^CosmeticSelectedSuffix.Length];
                else
                    owned.Add(key);
            }
            else if (token.TokenId.StartsWith(OocColorKeyPrefix))
            {
                var key = token.TokenId[OocColorKeyPrefix.Length..];
                if (key.EndsWith(OocColorSelectedSuffix))
                    colorId = key[..^OocColorSelectedSuffix.Length];
                else
                    ownedColors.Add(key);
            }
            else if (token.TokenId == OocColorExpireKey)
            {
                expireDay = token.Amount;
            }
        }

        _ownedCosmetics[player.UserId] = owned;
        _selectedCosmetics[player.UserId] = selected;
        _ownedOocColors[player.UserId] = ownedColors;
        _oocColorId[player.UserId] = colorId;
        _ownedGhosts[player.UserId] = ownedGhosts;
        _selectedGhost[player.UserId] = selectedGhost;

        if (expireDay > CoinOocColorCache.Today)
        {
            if (colorId != null && _prototypes.TryIndex<CoinOocColorPrototype>(colorId, out var colorProto))
                CoinOocColorCache.Set(player.UserId, colorProto.Color, expireDay);
            else
                CoinOocColorCache.Set(player.UserId, string.Empty, expireDay);
        }
        else
        {
            CoinOocColorCache.Remove(player.UserId);
        }
    }

    private void OnDisconnect(ICommonSession player)
    {
        _ownedCosmetics.Remove(player.UserId);
        _selectedCosmetics.Remove(player.UserId);
        _ownedOocColors.Remove(player.UserId);
        _oocColorId.Remove(player.UserId);
        _ownedGhosts.Remove(player.UserId);
        _selectedGhost.Remove(player.UserId);
        CoinOocColorCache.Remove(player.UserId);
    }

    private void OnOpen(CoinShopOpenRequestEvent msg, EntitySessionEventArgs args) =>
        SendState(args.SenderSession);

    private async void OnBuyCosmetic(CoinShopBuyCosmeticRequestEvent msg, EntitySessionEventArgs args)
    {
        var userId = args.SenderSession.UserId;

        if (!_prototypes.TryIndex<CoinCosmeticPrototype>(msg.CosmeticId, out var proto) ||
            IsOwned(userId, msg.CosmeticId) ||
            !_antagTokens.TrySpendBalance(userId, proto.Price, out _))
        {
            SendState(args.SenderSession);
            return;
        }

        await _db.SetPlayerAntagTokenAmount(userId.UserId, CosmeticKeyPrefix + msg.CosmeticId, 1);
        if (!_ownedCosmetics.TryGetValue(userId, out var ownedSet))
        {
            ownedSet = new HashSet<string>();
            _ownedCosmetics[userId] = ownedSet;
        }
        ownedSet.Add(msg.CosmeticId);
        SendState(args.SenderSession);
    }

    private async void OnSelectCosmetic(CoinShopSelectCosmeticRequestEvent msg, EntitySessionEventArgs args)
    {
        var userId = args.SenderSession.UserId;
        var oldSelected = _selectedCosmetics.TryGetValue(userId, out var value) ? value : null;

        if (msg.CosmeticId == null)
        {
            if (oldSelected != null)
                await _db.SetPlayerAntagTokenAmount(userId.UserId, SelectedKey(oldSelected), 0);

            _selectedCosmetics[userId] = null;
            SendState(args.SenderSession);
            return;
        }

        if (!IsOwned(userId, msg.CosmeticId))
        {
            SendState(args.SenderSession);
            return;
        }

        if (oldSelected != null && oldSelected != msg.CosmeticId)
            await _db.SetPlayerAntagTokenAmount(userId.UserId, SelectedKey(oldSelected), 0);

        await _db.SetPlayerAntagTokenAmount(userId.UserId, SelectedKey(msg.CosmeticId), 1);
        _selectedCosmetics[userId] = msg.CosmeticId;
        SendState(args.SenderSession);
    }

    private async void OnBuyOocColor(CoinShopBuyOocColorRequestEvent msg, EntitySessionEventArgs args)
    {
        var userId = args.SenderSession.UserId;

        if (!_prototypes.TryIndex<CoinOocColorPrototype>(msg.ColorId, out var proto) ||
            !_antagTokens.TrySpendBalance(userId, proto.Price, out _))
        {
            SendState(args.SenderSession);
            return;
        }

        // Renewal extends from the current expiry; a first purchase (or an expired one) starts fresh.
        var newExpire = (CoinOocColorCache.TryGetExpire(userId, out var currentExpire) ? currentExpire : CoinOocColorCache.Today)
            + OocColorDays;

        // Owned colors are never removed - buying another color keeps the previous ones selectable.
        await _db.SetPlayerAntagTokenAmount(userId.UserId, OocColorKeyPrefix + msg.ColorId, 1);
        await _db.SetPlayerAntagTokenAmount(userId.UserId, OocColorExpireKey, newExpire);
        await SelectOocColor(userId, msg.ColorId, newExpire);

        SendState(args.SenderSession);
    }

    private async void OnSelectOocColor(CoinShopSelectOocColorRequestEvent msg, EntitySessionEventArgs args)
    {
        var userId = args.SenderSession.UserId;

        if (msg.ColorId == null)
        {
            var oldColorId = _oocColorId.TryGetValue(userId, out var value) ? value : null;
            if (oldColorId != null)
                await _db.SetPlayerAntagTokenAmount(userId.UserId, OocColorKeyPrefix + oldColorId + OocColorSelectedSuffix, 0);

            _oocColorId[userId] = null;
            CoinOocColorCache.RemoveColor(userId);
            SendState(args.SenderSession);
            return;
        }

        // Free switching between colors of an active subscription.
        if (!IsOocColorOwned(userId, msg.ColorId) ||
            !CoinOocColorCache.TryGetExpire(userId, out var expire))
        {
            SendState(args.SenderSession);
            return;
        }

        await SelectOocColor(userId, msg.ColorId, expire);
        SendState(args.SenderSession);
    }

    private async Task SelectOocColor(NetUserId userId, string colorId, int expireDay)
    {
        var oldColorId = _oocColorId.TryGetValue(userId, out var value) ? value : null;
        if (oldColorId != null && oldColorId != colorId)
            await _db.SetPlayerAntagTokenAmount(userId.UserId, OocColorKeyPrefix + oldColorId + OocColorSelectedSuffix, 0);

        await _db.SetPlayerAntagTokenAmount(userId.UserId, OocColorKeyPrefix + colorId + OocColorSelectedSuffix, 1);

        if (!_ownedOocColors.TryGetValue(userId, out var ownedSet))
        {
            ownedSet = new HashSet<string>();
            _ownedOocColors[userId] = ownedSet;
        }
        ownedSet.Add(colorId);
        _oocColorId[userId] = colorId;

        if (_prototypes.TryIndex<CoinOocColorPrototype>(colorId, out var proto))
            CoinOocColorCache.Set(userId, proto.Color, expireDay);
    }

    private bool IsOocColorOwned(NetUserId userId, string colorId) =>
        _ownedOocColors.TryGetValue(userId, out var owned) && owned.Contains(colorId);

    private async void OnLootbox(CoinShopLootboxRequestEvent msg, EntitySessionEventArgs args)
    {
        var userId = args.SenderSession.UserId;

        if (!_antagTokens.TrySpendBalance(userId, LootboxCost, out _))
        {
            SendState(args.SenderSession);
            return;
        }

        var pick = RollRandomCosmetic();
        if (pick == null)
        {
            // Empty catalog: refund instead of eating the coins.
            _antagTokens.PayBalance(userId, LootboxCost);
            SendState(args.SenderSession);
            return;
        }

        var refund = 0;
        var duplicate = IsOwned(userId, pick.ID);
        if (duplicate)
        {
            refund = Math.Max(DuplicateRefundMin, pick.Price * DuplicateRefundPercent / 100);
            _antagTokens.PayBalance(userId, refund);
        }
        else
        {
            await _db.SetPlayerAntagTokenAmount(userId.UserId, CosmeticKeyPrefix + pick.ID, 1);
            if (!_ownedCosmetics.TryGetValue(userId, out var ownedSet))
            {
                ownedSet = new HashSet<string>();
                _ownedCosmetics[userId] = ownedSet;
            }
            ownedSet.Add(pick.ID);
        }

        RaiseNetworkEvent(new CoinShopRollResultEvent(pick.Name, pick.Rarity, refund, duplicate), args.SenderSession);
        SendState(args.SenderSession);
    }

    private async void OnBuyGhost(CoinShopBuyGhostRequestEvent msg, EntitySessionEventArgs args)
    {
        var userId = args.SenderSession.UserId;

        if (!_prototypes.TryIndex<CustomGhostPrototype>(msg.ThemeId, out var proto) ||
            !string.IsNullOrEmpty(proto.Ckey) ||
            proto.Price <= 0 ||
            IsGhostOwned(userId, msg.ThemeId) ||
            !_antagTokens.TrySpendBalance(userId, proto.Price, out _))
        {
            SendState(args.SenderSession);
            return;
        }

        await _db.SetPlayerAntagTokenAmount(userId.UserId, GhostKeyPrefix + msg.ThemeId, 1);
        if (!_ownedGhosts.TryGetValue(userId, out var set))
        {
            set = new HashSet<string>();
            _ownedGhosts[userId] = set;
        }
        set.Add(msg.ThemeId);
        SendState(args.SenderSession);
    }

    private async void OnSelectGhost(CoinShopSelectGhostRequestEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var userId = session.UserId;
        var oldSelected = _selectedGhost.TryGetValue(userId, out var value) ? value : null;

        if (msg.ThemeId != null && !IsGhostOwned(userId, msg.ThemeId))
        {
            SendState(session);
            return;
        }

        if (oldSelected != null)
            await _db.SetPlayerAntagTokenAmount(userId.UserId, GhostKeyPrefix + oldSelected + ":selected", 0);

        if (msg.ThemeId != null)
            await _db.SetPlayerAntagTokenAmount(userId.UserId, GhostKeyPrefix + msg.ThemeId + ":selected", 1);

        _selectedGhost[userId] = msg.ThemeId;

        // Live re-apply for players currently browsing as ghosts.
        if (session.AttachedEntity is { Valid: true } attached && HasComp<Shared.Ghost.GhostComponent>(attached))
        {
            if (msg.ThemeId == null)
                _customGhost.ApplyTheme(attached, "GhostThemeDefault");
            else
                await _customGhost.ApplyOwnedTheme(attached, userId);
        }

        SendState(session);
    }

    private bool IsGhostOwned(NetUserId userId, string themeId) =>
        _ownedGhosts.TryGetValue(userId, out var owned) && owned.Contains(themeId);

    private CoinCosmeticPrototype? RollRandomCosmetic()
    {
        var roll = _random.Next(100);
        var rarity = roll < RarityWeights[0]
            ? CoinRarity.Common
            : roll < RarityWeights[0] + RarityWeights[1]
                ? CoinRarity.Rare
                : roll < RarityWeights[0] + RarityWeights[1] + RarityWeights[2]
                    ? CoinRarity.Epic
                    : CoinRarity.Legendary;

        var pool = _prototypes.EnumeratePrototypes<CoinCosmeticPrototype>()
            .Where(p => p.Rarity == rarity)
            .ToList();

        if (pool.Count == 0)
        {
            // Rarity tier has no items: fall back to anything in the catalog.
            pool = _prototypes.EnumeratePrototypes<CoinCosmeticPrototype>().ToList();
        }

        return pool.Count > 0 ? _random.Pick(pool) : null;
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        if (args.Player == null)
            return;

        if (!_selectedCosmetics.TryGetValue(args.Player.UserId, out var cosmeticId) || cosmeticId == null)
            return;

        if (!_prototypes.TryIndex<CoinCosmeticPrototype>(cosmeticId, out var proto))
            return;

        var item = Spawn(proto.Item, Transform(args.Mob).Coordinates);
        _inventory.TryEquip(args.Mob, item, proto.Slot, silent: true);
    }

    private bool IsOwned(NetUserId userId, string cosmeticId) =>
        _ownedCosmetics.TryGetValue(userId, out var owned) && owned.Contains(cosmeticId);

    private async void SendState(ICommonSession session)
    {
        var userId = session.UserId;
        var balance = _antagTokens.GetBalance(userId);
        _ownedCosmetics.TryGetValue(userId, out var owned);
        _selectedCosmetics.TryGetValue(userId, out var selected);
        _oocColorId.TryGetValue(userId, out var colorId);
        _ownedOocColors.TryGetValue(userId, out var ownedColors);
        var colorActive = CoinOocColorCache.TryGetExpire(userId, out _);

        var cosmetics = _prototypes.EnumeratePrototypes<CoinCosmeticPrototype>()
            .OrderBy(p => p.Order)
            .ThenBy(p => p.Price)
            .Select(p => new CoinShopItemEntry(p.ID, p.Name, p.Price, p.Rarity, owned?.Contains(p.ID) ?? false, p.Icon.ToString()))
            .ToList();

        var colors = _prototypes.EnumeratePrototypes<CoinOocColorPrototype>()
            .OrderBy(p => p.Order)
            .Select(p => new CoinShopColorEntry(
                p.ID,
                p.Color,
                p.Price,
                colorActive && (ownedColors?.Contains(p.ID) ?? false),
                colorActive && colorId == p.ID))
            .ToList();

        _ownedGhosts.TryGetValue(userId, out var ghostOwned);
        _selectedGhost.TryGetValue(userId, out var ghostSelected);

        var ghosts = _prototypes.EnumeratePrototypes<CustomGhostPrototype>()
            .Where(p => p.Price >= 0 && string.IsNullOrEmpty(p.Ckey))
            .OrderBy(p => p.Order)
            .Select(p => new CoinShopGhostEntry(
                p.ID,
                string.IsNullOrEmpty(p.GhostName) ? p.ID : p.GhostName,
                p.GhostDescription,
                p.Price,
                p.Price == 0 || (ghostOwned?.Contains(p.ID) ?? false),
                p.Price == 0 ? ghostSelected == null : ghostSelected == p.ID,
                p.CustomSpritePath.ToString()))
            .ToList();

        RaiseNetworkEvent(new CoinShopStateEvent(balance, cosmetics, colors, selected, ghosts, ghostSelected), session);
    }

    private static string SelectedKey(string cosmeticId) => CosmeticKeyPrefix + cosmeticId + CosmeticSelectedSuffix;
}
