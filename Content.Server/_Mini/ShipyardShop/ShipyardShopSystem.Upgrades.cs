// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using Content.Shared._Mini.ShipyardShop;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Server._Mini.ShipyardShop;

public sealed partial class ShipyardShopSystem
{
    internal readonly record struct Offer(
        int ShieldTier, int ShieldCost, int EngineTier, int EngineCount, int EngineCost);

    private Offer GetOffer(string vessel, MappingDataNode? root)
    {
        if (root == null || !_prototypes.TryIndex<VesselPrototype>(vessel, out var proto))
            return default;

        return Quote(root, proto.Category);
    }

    // Only the top-level shuttle grid and its installed engines belong to this purchase.
    private static SequenceDataNode? GridComponents(MappingDataNode root, out int count)
    {
        count = 0;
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

        foreach (var node in groups)
        {
            if (node is not MappingDataNode group || !group.TryGet<SequenceDataNode>("entities", out var entities))
                continue;

            TryGetString(group, "proto", out var proto);
            foreach (var entry in entities)
            {
                if (entry is not MappingDataNode entity || !entity.TryGet<SequenceDataNode>("components", out var components))
                    continue;

                if (proto is not ("Thruster" or "SmallThruster" or "ThrusterLarge") ||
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
        if (GridComponents(root, out var count) is not { } components)
            return default;

        var tier = 1;
        if (ComponentNode(components, "ShipyardDrive") is { } drive &&
            (!TryGetString(drive, "tier", out var raw) || !int.TryParse(raw, out tier) || tier is < 1 or > 3))
            return default;

        var large = size == VesselSize.Large;
        var shieldCost = ComponentNode(components, "SectorDeflector") != null ? 0 : large ? 150_000 : 50_000;
        var perEngine = tier switch { 1 => 5_000, 2 => 10_000, _ => 0 };
        var price = (long) count * perEngine;
        return new Offer(large ? 2 : 1, shieldCost, tier, count, price > int.MaxValue ? 0 : (int) price);
    }

    internal static bool ApplyUpgrade(MappingDataNode root, Offer offer, ShipyardUpgradeRequestEvent msg, out int cost)
    {
        cost = 0;
        if (GridComponents(root, out _) is not { } components)
            return false;

        switch (msg.Kind)
        {
            case ShipyardUpgrade.Shield when msg.TargetTier == offer.ShieldTier &&
                offer.ShieldCost > 0 && msg.QuotedCost == offer.ShieldCost:
                components.Add(new MappingDataNode
                {
                    ["type"] = new ValueDataNode("SectorDeflector"),
                    ["shuttleTier"] = new ValueDataNode(offer.ShieldTier.ToString(CultureInfo.InvariantCulture)),
                });
                cost = offer.ShieldCost;
                return true;
            case ShipyardUpgrade.Engines when msg.TargetTier == offer.EngineTier + 1 &&
                offer.EngineCost > 0 && msg.QuotedCost == offer.EngineCost:
                var drive = ComponentNode(components, "ShipyardDrive");
                if (drive == null)
                {
                    drive = new MappingDataNode { ["type"] = new ValueDataNode("ShipyardDrive") };
                    components.Add(drive);
                }

                drive["tier"] = new ValueDataNode(msg.TargetTier.ToString(CultureInfo.InvariantCulture));
                cost = offer.EngineCost;
                return true;
            default:
                return false;
        }
    }

    private async void OnUpgrade(ShipyardUpgradeRequestEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_modifying.Add(session.UserId))
        {
            await SendState(session, Loc.GetString("shipyard-shop-busy"));
            return;
        }

        var owner = session.UserId.UserId;
        var charged = 0;
        var result = "shipyard-upgrade-failed";
        try
        {
            if (FindStored(owner, msg.Vessel, msg.Slot) is not { } file ||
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
