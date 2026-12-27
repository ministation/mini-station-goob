// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Mini.NtVault;

/// <summary>
/// Tracks whether a bluespace NT vault stayed intact until the event ended.
/// </summary>
[RegisterComponent]
public sealed partial class NtVaultProtectionComponent : Component
{
    /// <summary>Credits paid to each security crew member when the vault survives.</summary>
    [DataField]
    public int Reward = 20_000;

    public bool SnapshotTaken;
    public bool Breached;
    public bool Evaluated;

    public readonly List<EntityUid> Loot = new();
    public readonly List<EntityUid> Structures = new();
    public readonly List<(EntityUid Uid, int Count)> Stacks = new();
}
