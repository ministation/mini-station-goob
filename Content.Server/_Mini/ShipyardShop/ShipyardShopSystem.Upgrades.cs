// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mini.ShipyardShop;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Server._Mini.ShipyardShop;

public sealed partial class ShipyardShopSystem
{
    public const int SellRefundPercent = 80;
    private const string TurretSnapshotComponent = "ShuttleTurret";
    private const string TurretTierSnapshotComponent = "ShuttleTurretTier";
    private const string ArmamentTierSnapshotComponent = "ShipyardArmamentTier";

    internal readonly record struct Offer(
        int ShieldTier, int ShieldCost, int EngineTier, int EngineCount, int EngineCost,
        int ArmamentTier, int ArmamentCount, int ArmamentCost, int ArmamentValue);

    internal readonly record struct ArmamentSummary(int Tier, int Count, int Cost, int Value);

    private Offer GetOffer(string vessel, MappingDataNode? root)
    {
        if (root == null || !_prototypes.TryIndex<VesselPrototype>(vessel, out var proto))
            return default;

        return Quote(root, proto.Category);
    }

    // Only the top-level shuttle grid and its installed engines belong to this purchase.
    private static SequenceDataNode? GridComponents(MappingDataNode root, out int count, out string? gridUid)
    {
        count = 0;
        gridUid = null;
        if (!root.TryGet<SequenceDataNode>("entities", out var groups))
            return null;

        // Format 6 has no top-level grids list. Identify the unique MapGrid in both formats.
        string? gridId = null;
        SequenceDataNode? result = null;
        foreach (var node in groups)
        {
            if (node is not MappingDataNode group || !group.TryGet<SequenceDataNode>("entities", out var entities))
                continue;

            foreach (var entry in entities)
            {
                if (entry is not MappingDataNode entity || !entity.TryGet<SequenceDataNode>("components", out var components) ||
                    ComponentNode(components, "MapGrid") == null)
                    continue;

                if (result != null || !TryGetString(entity, "uid", out var id))
                    return null;

                gridId = id;
                result = components;
            }
        }

        if (result == null)
            return null;

        gridUid = gridId;
        foreach (var node in groups)
        {
            if (node is not MappingDataNode group || !group.TryGet<SequenceDataNode>("entities", out var entities))
                continue;

            TryGetString(group, "proto", out var proto);
            foreach (var entry in entities)
            {
                if (entry is not MappingDataNode entity || !entity.TryGet<SequenceDataNode>("components", out var components))
                    continue;

                if (proto is not ("Thruster" or "SmallThruster" or "ThrusterLarge" or "ThrusterTier2" or "ThrusterTier3") ||
                    ComponentNode(components, "Transform") is not { } transform ||
                    !TryGetString(transform, "parent", out var parent) || parent != gridId ||
                    (TryGetString(transform, "anchored", out var anchored) && bool.TryParse(anchored, out var fixedToGrid) && !fixedToGrid))
                    continue;

                count++;
            }
        }

        return result;
    }

    private static MappingDataNode? ComponentNode(SequenceDataNode components, string type)
    {
        foreach (var node in components)
        {
            if (node is MappingDataNode component && TryGetString(component, "type", out var name) && name == type)
                return component;
        }

        return null;
    }

    internal static Offer Quote(MappingDataNode root, VesselSize size)
    {
        if (GridComponents(root, out var count, out var gridId) is not { } components)
            return default;

        var tier = 1;
        if (ComponentNode(components, "ShipyardDrive") is { } drive &&
            (!TryGetString(drive, "tier", out var raw) || !int.TryParse(raw, out tier) || tier is < 1 or > 3))
            return default;

        var turretTiers = new List<int>();
        foreach (var (_, turretTier) in FindStoredTurrets(root, gridId))
            turretTiers.Add(turretTier);

        return MakeOffer(size, tier, count, ComponentNode(components, "SectorDeflector") != null,
            SummarizeArmament(turretTiers));
    }

    internal static Offer MakeOffer(VesselSize size, int tier, int engineCount, bool shieldInstalled,
        ArmamentSummary armament)
    {
        var large = size == VesselSize.Large;
        var shieldCost = shieldInstalled ? 0 : large ? 150_000 : 50_000;
        var perEngine = tier switch { 1 => 5_000, 2 => 10_000, _ => 0 };
        var price = (long) engineCount * perEngine;
        return new Offer(large ? 2 : 1, shieldCost, tier, engineCount, price > int.MaxValue ? 0 : (int) price,
            armament.Tier, armament.Count, armament.Cost, armament.Value);
    }

    internal static ArmamentSummary SummarizeArmament(IReadOnlyList<int> tiers)
    {
        if (tiers.Count == 0)
            return default;

        var minTier = ShuttleTurretTiers.MaxTier;
        long value = 0;
        foreach (var raw in tiers)
        {
            var tier = Math.Clamp(raw, 1, ShuttleTurretTiers.MaxTier);
            minTier = Math.Min(minTier, tier);
            value += ShuttleTurretTiers.InvestedCredits(tier);
        }

        long cost = 0;
        if (minTier < ShuttleTurretTiers.MaxTier)
        {
            var next = minTier + 1;
            var perTurret = ShuttleTurretTiers.UpgradeCredits(next);
            foreach (var raw in tiers)
            {
                if (Math.Clamp(raw, 1, ShuttleTurretTiers.MaxTier) < next)
                    cost += perTurret;
            }
        }

        return new ArmamentSummary(minTier, tiers.Count, CapOfferValue(cost), CapOfferValue(value));
    }

    private static int CapOfferValue(long value) => value > int.MaxValue ? 0 : (int) value;

    // Every turret is identified by its base prototype or by the saved ShuttleTurret component.
    private static List<(SequenceDataNode Components, int Tier)> FindStoredTurrets(MappingDataNode root, string? gridId)
    {
        var turrets = new List<(SequenceDataNode Components, int Tier)>();
        if (!root.TryGet<SequenceDataNode>("entities", out var groups))
            return turrets;

        foreach (var node in groups)
        {
            if (node is not MappingDataNode group || !group.TryGet<SequenceDataNode>("entities", out var entities))
                continue;

            TryGetString(group, "proto", out var proto);
            var isTurretPrototype = ShuttleTurretTiers.IsTurretPrototype(proto);
            foreach (var entry in entities)
            {
                if (entry is not MappingDataNode entity ||
                    !entity.TryGet<SequenceDataNode>("components", out var components))
                    continue;

                if (!isTurretPrototype &&
                    ComponentNode(components, TurretSnapshotComponent) == null &&
                    ComponentNode(components, TurretTierSnapshotComponent) == null)
                    continue;

                if (ComponentNode(components, "Transform") is { } transform)
                {
                    if (gridId != null && TryGetString(transform, "parent", out var parent) && parent != gridId)
                        continue;
                    if (TryGetString(transform, "anchored", out var anchored) &&
                        bool.TryParse(anchored, out var fixedToGrid) && !fixedToGrid)
                        continue;
                }

                var tier = 1;
                if (ComponentNode(components, TurretTierSnapshotComponent) is { } tierNode &&
                    TryGetString(tierNode, "tier", out var rawTier) &&
                    int.TryParse(rawTier, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                {
                    tier = Math.Clamp(parsed, 1, ShuttleTurretTiers.MaxTier);
                }

                turrets.Add((components, tier));
            }
        }

        return turrets;
    }

    private static void SetStoredTier(SequenceDataNode components, int tier)
    {
        var node = ComponentNode(components, TurretTierSnapshotComponent);
        if (node == null)
        {
            node = new MappingDataNode { ["type"] = new ValueDataNode(TurretTierSnapshotComponent) };
            components.Add(node);
        }

        node["tier"] = new ValueDataNode(tier.ToString(CultureInfo.InvariantCulture));
    }

    private static void SetStoredArmamentTier(SequenceDataNode components, int tier)
    {
        var node = ComponentNode(components, ArmamentTierSnapshotComponent);
        if (node == null)
        {
            node = new MappingDataNode { ["type"] = new ValueDataNode(ArmamentTierSnapshotComponent) };
            components.Add(node);
        }

        var clamped = Math.Clamp(tier, 1, ShuttleTurretTiers.MaxTier);
        node["tier"] = new ValueDataNode(clamped.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    ///     Credits (or telecrystals) paid back when an owned vessel is sold. Installed upgrades count too,
    ///     so a fully upgraded shuttle keeps a flat <see cref="SellRefundPercent"/> refund of what was invested.
    /// </summary>
    internal static int GetSellPrice(VesselPrototype vessel, Offer offer, bool telecrystals)
    {
        long basePrice = vessel.GetPrice(telecrystals);
        long upgrades = 0;
        if (offer.ShieldTier > 0 && offer.ShieldCost == 0)
            upgrades += offer.ShieldTier >= 2 ? 150_000 : 50_000;
        if (offer.EngineCount > 0 && offer.EngineTier >= 2)
            upgrades += (long) offer.EngineCount * (offer.EngineTier >= 3 ? 15_000 : 5_000);
        upgrades += offer.ArmamentValue;

        var upgradeValue = telecrystals ? (upgrades + 999) / 1000 : upgrades;
        var total = basePrice + upgradeValue;
        return (int) Math.Min(int.MaxValue, total * SellRefundPercent / 100);
    }

    /// <summary>Converts a credit price to the console currency (1000 credits per telecrystal, rounded up).</summary>
    internal static int ToConsoleCost(int credits, bool telecrystals)
    {
        if (credits <= 0)
            return 0;

        return telecrystals ? Math.Max(1, (int) ((credits + 999L) / 1000)) : credits;
    }

    internal static bool ApplyUpgrade(MappingDataNode root, Offer offer, ShipyardUpgradeRequestEvent msg, out int cost) =>
        ApplyUpgrade(root, offer, msg.Kind, msg.TargetTier, msg.QuotedCost, out cost);

    internal static bool ApplyUpgrade(MappingDataNode root, Offer offer, ShipyardUpgrade kind, int targetTier,
        int quotedCost, out int cost)
    {
        cost = 0;
        if (GridComponents(root, out _, out var gridId) is not { } components)
            return false;

        switch (kind)
        {
            case ShipyardUpgrade.Shield when targetTier == offer.ShieldTier &&
                offer.ShieldCost > 0 && quotedCost == offer.ShieldCost:
                components.Add(new MappingDataNode
                {
                    ["type"] = new ValueDataNode("SectorDeflector"),
                    ["shuttleTier"] = new ValueDataNode(offer.ShieldTier.ToString(CultureInfo.InvariantCulture)),
                });
                cost = offer.ShieldCost;
                return true;
            case ShipyardUpgrade.Engines when targetTier == offer.EngineTier + 1 &&
                offer.EngineCost > 0 && quotedCost == offer.EngineCost:
                var drive = ComponentNode(components, "ShipyardDrive");
                if (drive == null)
                {
                    drive = new MappingDataNode { ["type"] = new ValueDataNode("ShipyardDrive") };
                    components.Add(drive);
                }

                drive["tier"] = new ValueDataNode(targetTier.ToString(CultureInfo.InvariantCulture));
                cost = offer.EngineCost;
                return true;
            case ShipyardUpgrade.Armament when targetTier == offer.ArmamentTier + 1 &&
                offer.ArmamentCost > 0 && quotedCost == offer.ArmamentCost:
                var changed = 0;
                foreach (var (turretComponents, tier) in FindStoredTurrets(root, gridId))
                {
                    if (tier >= targetTier)
                        continue;

                    SetStoredTier(turretComponents, targetTier);
                    changed++;
                }

                if (changed == 0)
                    return false;

                SetStoredArmamentTier(components, targetTier);
                cost = offer.ArmamentCost;
                return true;
            default:
                return false;
        }
    }

    private async void OnUpgrade(ShipyardUpgradeRequestEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (_shipyard.Trading.Contains(session.UserId.UserId) || !_modifying.Add(session.UserId))
        {
            await SendState(session, Loc.GetString("shipyard-shop-busy"));
            return;
        }

        var owner = session.UserId.UserId;
        var charged = 0;
        var result = "shipyard-upgrade-failed";
        try
        {
            if (_listings.ContainsKey((session.UserId, msg.Vessel, msg.Slot)))
                result = "ship-market-listed-lock";
            else if (FindStored(owner, msg.Vessel, msg.Slot) is not { } file ||
                ReadSnapshot(file.Path) is not { } root ||
                !ApplyUpgrade(root, GetOffer(file.Vessel, root), msg, out var cost))
            {
                result = "shipyard-upgrade-stale";
            }
            else if (await _db.ChangePayrollBalance(owner, false, -cost) == null)
            {
                result = "shipyard-upgrade-poor";
            }
            else
            {
                charged = cost;
                // A recall may have happened while the wallet transaction was pending.
                if (FindStored(owner, msg.Vessel, msg.Slot) is { } current && current.Path == file.Path &&
                    ReadSnapshot(current.Path) is { } latest &&
                    ApplyUpgrade(latest, GetOffer(current.Vessel, latest), msg, out var confirmed) &&
                    confirmed == cost && SaveSnapshot(current.Path, latest))
                {
                    charged = 0;
                    result = "shipyard-upgrade-success";
                }
            }
        }
        catch (Exception e)
        {
            _sawmill.Error($"Shipyard upgrade failed for {owner}: {e}");
        }
        finally
        {
            if (charged > 0)
            {
                try
                {
                    if (await _db.ChangePayrollBalance(owner, false, charged) == null)
                        throw new InvalidOperationException("Wallet rejected refund.");
                }
                catch (Exception e)
                {
                    result = "shipyard-upgrade-refund-error";
                    _sawmill.Error($"Refund of {charged} credits failed for {owner}: {e}");
                }
            }

            _modifying.Remove(session.UserId);
        }

        await SendState(session, Loc.GetString(result), result == "shipyard-upgrade-success");
    }
}
