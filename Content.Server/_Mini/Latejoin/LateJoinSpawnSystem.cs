// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.GameTicking;
using Robust.Shared.Network;

namespace Content.Server._Mini.Latejoin;

/// <summary>
/// Remembers the late-join spawn choice of each player: the outpost grid they picked,
/// or <see cref="EntityUid.Invalid"/> if they explicitly picked the station.
/// </summary>
public sealed class LateJoinSpawnSystem : EntitySystem
{
    private readonly Dictionary<NetUserId, EntityUid> _pending = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _pending.Clear());
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        _pending.Remove(ev.Player.UserId);
    }

    public void Set(NetUserId player, EntityUid outpost)
    {
        _pending[player] = outpost;
    }

    public bool TryTake(NetUserId player, out EntityUid outpost)
    {
        return _pending.Remove(player, out outpost);
    }

    public void Clear(NetUserId player)
    {
        _pending.Remove(player);
    }
}
