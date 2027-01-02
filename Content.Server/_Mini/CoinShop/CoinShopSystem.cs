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
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.CoinShop;

/// <summary>
/// Coin shop: ghost themes. Ownership is stored in player_antag_token rows
/// ("ghost-theme:{id}", "ghost-theme:{id}:selected"), spending goes through
/// AntagTokenSystem so the in-memory balance stays authoritative.
/// </summary>
public sealed class CoinShopSystem : EntitySystem
{
    [Dependency] private readonly AntagTokenSystem _antagTokens = default!;
    [Dependency] private readonly CustomGhostSystem _customGhost = default!;
    [Dependency] private readonly IServerDbManager _db = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly UserDbDataManager _userDb = default!;

    private readonly Dictionary<NetUserId, HashSet<string>> _ownedGhosts = new();
    private readonly Dictionary<NetUserId, string?> _selectedGhost = new();

    private const string GhostKeyPrefix = "ghost-theme:";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<CoinShopOpenRequestEvent>(OnOpen);
        SubscribeNetworkEvent<CoinShopBuyGhostRequestEvent>(OnBuyGhost);
        SubscribeNetworkEvent<CoinShopSelectGhostRequestEvent>(OnSelectGhost);

        _userDb.AddOnLoadPlayer(LoadPlayerData);
        _userDb.AddOnPlayerDisconnect(OnDisconnect);
    }

    private async Task LoadPlayerData(ICommonSession player, CancellationToken cancel)
    {
        var tokens = await _db.GetPlayerAntagTokens(player.UserId.UserId, cancel);

        var ownedGhosts = new HashSet<string>();
        string? selectedGhost = null;

        foreach (var token in tokens)
        {
            if (token.Amount <= 0 || !token.TokenId.StartsWith(GhostKeyPrefix))
                continue;

            var ghostId = token.TokenId[GhostKeyPrefix.Length..];
            if (ghostId.EndsWith(":selected"))
                selectedGhost = ghostId[..^":selected".Length];
            else
                ownedGhosts.Add(ghostId);
        }

        _ownedGhosts[player.UserId] = ownedGhosts;
        _selectedGhost[player.UserId] = selectedGhost;
    }

    private void OnDisconnect(ICommonSession player)
    {
        _ownedGhosts.Remove(player.UserId);
        _selectedGhost.Remove(player.UserId);
    }

    private void OnOpen(CoinShopOpenRequestEvent msg, EntitySessionEventArgs args) =>
        SendState(args.SenderSession);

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

    private async void SendState(ICommonSession session)
    {
        var userId = session.UserId;
        var balance = _antagTokens.GetBalance(userId);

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

        RaiseNetworkEvent(new CoinShopStateEvent(balance, ghosts, ghostSelected), session);
    }
}
