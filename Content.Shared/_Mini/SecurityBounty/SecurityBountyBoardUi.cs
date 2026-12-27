// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.SecurityBounty;

[Serializable, NetSerializable]
public enum SecurityBountyUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum SecurityBountyDifficulty : byte
{
    Easy,
    Normal,
    Hard,
}

[Serializable, NetSerializable]
public enum SecurityBountyWealth : byte
{
    Modest,
    Affluent,
    Rich,
}

[Serializable, NetSerializable]
public enum SecurityBountyCurrency : byte
{
    UplinkTokens,
    Credits,
}

[Serializable, NetSerializable]
public sealed class SecurityBountyEntry
{
    /// <summary>Stable opaque target id, echoed back in <see cref="SecurityBountyRedeemMessage"/>.</summary>
    public string Id = string.Empty;

    /// <summary>Character name shown on the warrant card.</summary>
    public string Name = string.Empty;

    /// <summary>Localization key for the target's role.</summary>
    public LocId Role;

    /// <summary>Task difficulty rolled by the server once per target.</summary>
    public SecurityBountyDifficulty Difficulty;

    /// <summary>Target wealth tier derived by the server from the target's bank balance.</summary>
    public SecurityBountyWealth Wealth;

    /// <summary>Extra reward tokens for the target's role/rank, fixed by the server in the round profile.</summary>
    public int RoleBonus;

    /// <summary>Single currency this warrant pays out. Chosen by the server per target.</summary>
    public SecurityBountyCurrency Currency;

    /// <summary>Reward was already paid out for this target this round.</summary>
    public bool Redeemed;

    /// <summary>Credits paid per reward token.</summary>
    public const int CreditsPerReward = 1000;

    /// <summary>Base reward in security uplink tokens for the task difficulty.</summary>
    public static int BaseReward(SecurityBountyDifficulty difficulty) => difficulty switch
    {
        SecurityBountyDifficulty.Easy => 4,
        SecurityBountyDifficulty.Normal => 7,
        SecurityBountyDifficulty.Hard => 10,
        _ => 4,
    };

    /// <summary>Extra tokens for the target's wealth.</summary>
    public static int WealthBonus(SecurityBountyWealth wealth) => wealth switch
    {
        SecurityBountyWealth.Modest => 0,
        SecurityBountyWealth.Affluent => 2,
        SecurityBountyWealth.Rich => 4,
        _ => 0,
    };

    /// <summary>Credit balance at which a target counts as affluent (100,000).</summary>
    public const int AffluentCredits = 100_000;

    /// <summary>Credit balance at which a target counts as rich (500,000).</summary>
    public const int RichCredits = 500_000;

    /// <summary>Telecrystal balance at which a target counts as affluent (50).</summary>
    public const int AffluentTelecrystals = 50;

    /// <summary>Telecrystal balance at which a target counts as rich (200).</summary>
    public const int RichTelecrystals = 200;

    /// <summary>
    /// Wealth tier for a bank balance. Credits: modest below 100,000, affluent 100,000 to 499,999,
    /// rich from 500,000. Telecrystals: modest below 50, affluent 50 to 199, rich from 200.
    /// Missing, negative or unreadable balances count as modest.
    /// </summary>
    public static SecurityBountyWealth WealthForBalance(int balance, bool usesTelecrystals)
    {
        if (usesTelecrystals)
        {
            if (balance >= RichTelecrystals)
                return SecurityBountyWealth.Rich;
            if (balance >= AffluentTelecrystals)
                return SecurityBountyWealth.Affluent;
            return SecurityBountyWealth.Modest;
        }

        if (balance >= RichCredits)
            return SecurityBountyWealth.Rich;
        if (balance >= AffluentCredits)
            return SecurityBountyWealth.Affluent;
        return SecurityBountyWealth.Modest;
    }

    /// <summary>Reward in security uplink tokens for task difficulty, target wealth and role bonus (4..18).</summary>
    public static int RewardFor(SecurityBountyDifficulty difficulty, SecurityBountyWealth wealth, int roleBonus = 0) =>
        BaseReward(difficulty) + WealthBonus(wealth) + roleBonus;

    /// <summary>Reward in security uplink tokens. Computed on both sides, not serialized.</summary>
    public int Reward => RewardFor(Difficulty, Wealth, RoleBonus);

    /// <summary>Reward in credits (reward * 1000). Computed on both sides, not serialized.</summary>
    public int Credits => Reward * CreditsPerReward;
}

[Serializable, NetSerializable]
public sealed class SecurityBountyBoardState : BoundUserInterfaceState
{
    public List<SecurityBountyEntry> Entries;

    public SecurityBountyBoardState(List<SecurityBountyEntry> entries)
    {
        Entries = entries;
    }
}

[Serializable, NetSerializable]
public sealed class SecurityBountyRedeemMessage : BoundUserInterfaceMessage
{
    public string Id;

    public SecurityBountyRedeemMessage(string id)
    {
        Id = id;
    }
}

[Serializable, NetSerializable]
public sealed class SecurityBountySelectMessage : BoundUserInterfaceMessage
{
    public string Id;

    public SecurityBountySelectMessage(string id)
    {
        Id = id;
    }
}
