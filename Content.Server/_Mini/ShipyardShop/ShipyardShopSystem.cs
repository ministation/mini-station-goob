// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server._Arcane.Cleaning;
using Content.Server._NF.Shipyard.Systems;
using Content.Shared.Light.Components;
using Content.Shared.Tag;
using Content.Shared._Mini.ShipyardShop;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Server.Player;
using Robust.Shared.ContentPack;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.Server._Mini.ShipyardShop;

/// <summary>
///     Lobby shop's shipyard tab: lists vessels persisted in the player's hangar and repairs their
///     saved damage for personal credits.
/// </summary>
public sealed partial class ShipyardShopSystem : EntitySystem
{
    [Dependency] private readonly IServerDbManager _db = default!;
    [Dependency] private readonly IResourceManager _resources = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly ShipyardSystem _shipyard = default!;

    public const int RepairBaseCost = 25;
    public const int RepairCostPerDamage = 2;
    /// <summary>Repair estimate per destroyed hull tile or anchored structure missing from the blueprint.</summary>
    public const double StructuralDamagePerPart = 5;
    /// <summary>Repair estimate per loose puddle or AutoCleaning-eligible piece of litter.</summary>
    public const double CleanupDamagePerItem = 1;
    /// <summary>Repair estimate per broken or missing light bulb.</summary>
    public const double LampDamage = 1;
    // Robust strips the "Component" suffix when saving component type ids.
    public const string DamageSnapshotComponent = "StoredShipDamage";
    private const string SyntheticSnapshotComponent = "StoredShipDamageComponent";

    private readonly HashSet<NetUserId> _modifying = new();
    private ISawmill _sawmill = default!;

    public override void Initialize()
    {
        base.Initialize();
        _sawmill = Logger.GetSawmill("shipyard-shop");
        InitializeMarket();
        SubscribeNetworkEvent<ShipyardShopOpenRequestEvent>(OnOpen);
        SubscribeNetworkEvent<ShipyardShopRepairRequestEvent>(OnRepair);
        SubscribeNetworkEvent<ShipyardUpgradeRequestEvent>(OnUpgrade);
    }

    private async void OnOpen(ShipyardShopOpenRequestEvent msg, EntitySessionEventArgs args)
    {
        try
        {
            await SendState(args.SenderSession);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to send shipyard shop state: {e}");
        }
    }

    private async void OnRepair(ShipyardShopRepairRequestEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (_shipyard.Trading.Contains(session.UserId.UserId) || !_modifying.Add(session.UserId))
        {
            await SendState(session, Loc.GetString("shipyard-shop-busy"));
            return;
        }

        var owner = session.UserId.UserId;
        var charged = 0;
        try
        {
            if (_listings.ContainsKey((session.UserId, msg.Vessel, msg.Slot)))
            {
                await SendState(session, Loc.GetString("ship-market-listed-lock"));
                return;
            }

            if (FindStored(owner, msg.Vessel, msg.Slot) is not { } file)
            {
                await SendState(session, Loc.GetString("shipyard-shop-not-found"));
                return;
            }

            var vesselName = LocalizedVesselName(file.Vessel);
            var root = ReadSnapshot(file.Path);
            var vessel = _prototypes.TryIndex<VesselPrototype>(file.Vessel, out var proto) ? proto : null;
            if (root != null && vessel != null && _shipyard.IsRepairBlocked(root, vessel))
            {
                await SendState(session, Loc.GetString("shipyard-shop-too-damaged", ("vessel", vesselName)));
                return;
            }

            var damage = root == null ? 0 : GetStoredDamage(root, _prototypes);
            if (damage <= 0)
            {
                await SendState(session, Loc.GetString("shipyard-shop-already-repaired", ("vessel", vesselName)));
                return;
            }

            var cost = GetRepairCost(damage);
            var wallet = await _db.ChangePayrollBalance(owner, false, 0);
            if (wallet is not { } currentWallet || currentWallet.Credits < cost)
            {
                await SendState(session, Loc.GetString("shipyard-shop-insufficient", ("amount", cost)));
                return;
            }

            if (await _db.ChangePayrollBalance(owner, false, -cost) is null)
            {
                await SendState(session, Loc.GetString("shipyard-shop-insufficient", ("amount", cost)));
                return;
            }

            charged = cost;
            if (!TryRepairStoredShip(file.Path, vessel))
            {
                charged = 0;
                await _db.ChangePayrollBalance(owner, false, cost);
                await SendState(session, Loc.GetString("shipyard-shop-error"));
                return;
            }

            charged = 0;
            await SendState(session,
                Loc.GetString("shipyard-shop-repaired", ("vessel", vesselName)), true);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Shipyard repair failed for {session.UserId}: {e}");
            if (charged > 0)
            {
                try
                {
                    await _db.ChangePayrollBalance(owner, false, charged);
                }
                catch (Exception refundError)
                {
                    _sawmill.Error($"Shipyard repair refund failed for {session.UserId}: {refundError}");
                }
            }

            await SendState(session, Loc.GetString("shipyard-shop-error"));
        }
        finally
        {
            _modifying.Remove(session.UserId);
        }
    }

    private ShipyardSystem.StoredShipFile? FindStored(Guid owner, string vessel, int slot)
    {
        foreach (var file in _shipyard.GetStoredShipFiles(owner))
        {
            if (file.Vessel == vessel && file.Slot == slot && !_shipyard.ListedShips.Contains(file.Path))
                return file;
        }

        return null;
    }

    private async Task SendState(ICommonSession session, string? message = null, bool success = false)
    {
        var owner = session.UserId.UserId;
        var credits = 0;
        var haveWallet = true;
        try
        {
            var wallet = await _db.ChangePayrollBalance(owner, false, 0);
            if (wallet is { } current)
                credits = current.Credits;
            else
                haveWallet = false;
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to read shipyard shop wallet for {session.UserId}: {e}");
            haveWallet = false;
        }

        if (!haveWallet && message == null)
            message = Loc.GetString("shipyard-shop-unavailable");

        var vessels = new List<ShipyardShopVesselEntry>();
        foreach (var file in _shipyard.GetStoredShipFiles(owner))
        {
            var root = ReadSnapshot(file.Path);
            var damage = 0.0;
            var damagePercent = 0;
            if (root != null)
            {
                damage = GetStoredDamage(root, _prototypes, out var hullDamage);
                var vessel = _prototypes.TryIndex<VesselPrototype>(file.Vessel, out var proto) ? proto : null;
                damagePercent = _shipyard.GetStoredDamagePercent(root, vessel, hullDamage, damage);
            }
            var offer = GetOffer(file.Vessel, root);
            vessels.Add(new ShipyardShopVesselEntry(
                file.Vessel,
                LocalizedVesselName(file.Vessel),
                file.Slot,
                (int) Math.Ceiling(damage),
                GetRepairCost(damage),
                offer.ShieldTier, offer.ShieldCost, offer.EngineTier, offer.EngineCount, offer.EngineCost,
                offer.ArmamentTier, offer.ArmamentCount, offer.ArmamentCost, damagePercent));
        }

        vessels.Sort((a, b) =>
        {
            var cmp = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            if (cmp != 0)
                return cmp;
            cmp = string.CompareOrdinal(a.Vessel, b.Vessel);
            return cmp != 0 ? cmp : a.Slot.CompareTo(b.Slot);
        });

        if (!_players.TryGetSessionById(session.UserId, out var currentSession) || currentSession != session)
            return;

        RaiseNetworkEvent(new ShipyardShopStateEvent(credits, vessels, message, success), session);
    }

    /// <summary>Cost in personal credits to repair the given amount of saved damage.</summary>
    public static int GetRepairCost(double damage)
    {
        if (damage <= 0)
            return 0;

        var points = Math.Ceiling(damage);
        var cost = RepairBaseCost + points * RepairCostPerDamage;
        return (int) Math.Min(int.MaxValue, cost);
    }

    /// <summary>
    /// Share of hull durability lost, 1..100 when damaged and 0 when intact. Lamp and litter-only
    /// damage stays at 1% so the UI never calls a damaged vessel intact. Without blueprint hull data
    /// the raw repair estimate is shown instead.
    /// </summary>
    public static int GetDamagePercent(double hullLost, double hullMax, double rawDamage)
    {
        if (rawDamage <= 0)
            return 0;

        if (hullMax > 0)
            return (int) Math.Clamp(Math.Ceiling(Math.Max(0, hullLost) / hullMax * 100), 1, 100);

        return (int) Math.Clamp(Math.Ceiling(rawDamage), 1, 100);
    }

    private string LocalizedVesselName(string vesselId)
    {
        if (_prototypes.TryIndex<VesselPrototype>(vesselId, out var vessel) &&
            Loc.TryGetString(vessel.Name, out var name))
        {
            return name;
        }

        return vesselId;
    }

    private MappingDataNode? ReadSnapshot(ResPath path) => ReadSnapshot(_resources, path, _sawmill);

    internal static MappingDataNode? ReadSnapshot(IResourceManager resources, ResPath path, ISawmill? log = null)
    {
        try
        {
            if (!resources.UserData.TryReadAllText(path, out var text))
                return null;

            using var reader = new StringReader(text);
            var document = DataNodeParser.ParseYamlStream(reader).FirstOrDefault();
            return document?.Root as MappingDataNode;
        }
        catch (Exception e)
        {
            log?.Warning($"Could not read stored ship {path}: {e}");
            return null;
        }
    }

    /// <summary>
    /// Sums every damage value stored in StoredShipDamageComponent entries of a saved map, plus repair
    /// estimates for broken lamps and legacy puddles/litter that survived an older snapshot.
    /// </summary>
    public static double GetStoredDamage(MappingDataNode root, IPrototypeManager? prototypes = null) =>
        GetStoredDamage(root, prototypes, out _);

    /// <summary>
    /// Same as GetStoredDamage, but <paramref name="hullDamage"/> returns only the damage saved on
    /// entities, without structural, lamp or litter estimates.
    /// </summary>
    public static double GetStoredDamage(MappingDataNode root, IPrototypeManager? prototypes, out double hullDamage)
    {
        var total = 0.0;
        hullDamage = 0.0;
        if (!root.TryGet<SequenceDataNode>("entities", out var groups))
            return 0;

        string? gridUid = null;
        foreach (var groupNode in groups)
        {
            if (groupNode is not MappingDataNode group ||
                !group.TryGet<SequenceDataNode>("entities", out var entities))
                continue;

            foreach (var entityNode in entities)
            {
                if (entityNode is not MappingDataNode entity ||
                    !entity.TryGet<SequenceDataNode>("components", out var components))
                    continue;

                foreach (var componentNode in components)
                {
                    if (componentNode is not MappingDataNode component ||
                        !TryGetString(component, "type", out var type))
                        continue;

                    if (type == "MapGrid" && gridUid == null && TryGetString(entity, "uid", out var uid))
                        gridUid = uid;

                    if (!IsDamageSnapshot(type))
                        continue;

                    if (component.TryGet<MappingDataNode>("damage", out var damage))
                    {
                        foreach (var (entityKey, damageNode) in damage.Children)
                        {
                            if (entityKey == "invalid")
                                continue;
                            var amount = GetNodeDamage(damageNode);
                            total += amount;
                            hullDamage += amount;
                        }
                    }

                    if (component.TryGet<ValueDataNode>("structuralDamage", out var structural) &&
                        double.TryParse(structural.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var missingParts))
                        total += missingParts;
                }
            }
        }

        var brokenBulbs = 0;
        var puddles = 0;
        var litter = 0;
        var fixtures = new List<string>();
        var bulbParents = new HashSet<string>();

        foreach (var groupNode in groups)
        {
            if (groupNode is not MappingDataNode group ||
                !group.TryGet<SequenceDataNode>("entities", out var entities))
                continue;

            TryGetString(group, "proto", out var groupProto);
            var proto = ResolvePrototype(prototypes, groupProto);
            var protoExpectsBulb = ProtoExpectsBulb(proto);

            foreach (var entityNode in entities)
            {
                if (entityNode is not MappingDataNode entity)
                    continue;

                string? uid = TryGetString(entity, "uid", out var rawUid) ? rawUid : null;
                string? parent = null;
                string? bulbState = null;
                var explicitBulb = false;
                var explicitPuddle = false;
                var explicitAnchored = false;
                if (entity.TryGet<SequenceDataNode>("components", out var components))
                {
                    foreach (var componentNode in components)
                    {
                        if (componentNode is not MappingDataNode component ||
                            !TryGetString(component, "type", out var type))
                            continue;

                        switch (type)
                        {
                            case "Transform":
                                if (TryGetString(component, "parent", out var parentUid))
                                    parent = parentUid;
                                if (TryGetString(component, "anchored", out var anchored))
                                    explicitAnchored = anchored == "true";
                                break;
                            case "Puddle":
                                explicitPuddle = true;
                                break;
                            case "LightBulb":
                                explicitBulb = true;
                                if (TryGetString(component, "startingState", out var state))
                                    bulbState = state;
                                break;
                        }
                    }
                }

                if (explicitPuddle || ProtoHasComponent(proto, "Puddle") ||
                    prototypes == null && groupProto.StartsWith("Puddle", StringComparison.Ordinal))
                    puddles++;

                var bulb = explicitBulb || ProtoHasComponent(proto, "LightBulb");
                if (bulb)
                {
                    if (parent != null)
                        bulbParents.Add(parent);

                    var state = LightBulbState.Normal;
                    if (proto != null && proto.Components.TryGetValue("LightBulb", out var bulbEntry) &&
                        bulbEntry.Component is LightBulbComponent protoBulb)
                        state = protoBulb.State;
                    if (bulbState != null && Enum.TryParse<LightBulbState>(bulbState, out var parsedState))
                        state = parsedState;

                    if (state is LightBulbState.Broken or LightBulbState.Burned)
                        brokenBulbs++;
                }

                if (protoExpectsBulb && uid != null)
                    fixtures.Add(uid);

                if (!explicitAnchored && IsCleanableTrashPrototype(proto) &&
                    (gridUid == null || parent == null || parent == gridUid))
                    litter++;
            }
        }

        foreach (var fixture in fixtures)
        {
            if (!bulbParents.Contains(fixture))
                brokenBulbs++;
        }

        total += brokenBulbs * LampDamage;
        total += (puddles + litter) * CleanupDamagePerItem;
        return total;
    }

    private static EntityPrototype? ResolvePrototype(IPrototypeManager? prototypes, string protoId)
    {
        if (prototypes == null || string.IsNullOrEmpty(protoId))
            return null;

        return prototypes.TryIndex<EntityPrototype>(protoId, out var proto) ? proto : null;
    }

    private static bool ProtoHasComponent(EntityPrototype? proto, string component) =>
        proto != null && proto.Components.ContainsKey(component);

    private static bool ProtoExpectsBulb(EntityPrototype? proto)
    {
        if (proto == null ||
            !proto.Components.TryGetValue("PoweredLight", out var entry) ||
            entry.Component is not PoweredLightComponent light)
            return false;

        return light.HasLampOnSpawn != null;
    }

#pragma warning disable RA0002 // Read-only tag check against the shared cleaning tag sets.
    private static bool IsCleanableTrashPrototype(EntityPrototype? proto)
    {
        if (proto == null ||
            !proto.Components.TryGetValue("Tag", out var entry) ||
            entry.Component is not TagComponent tags)
            return false;

        return tags.Tags.Overlaps(AutoCleaningSystem.CleaningTags) &&
               !tags.Tags.Overlaps(AutoCleaningSystem.DisallowedTags);
    }
#pragma warning restore RA0002

    /// <summary>How many blueprint tiles and anchored structures are missing from a saved map.</summary>
    public static int GetStoredMissingParts(MappingDataNode root)
    {
        if (!root.TryGet<SequenceDataNode>("entities", out var groups))
            return 0;

        var missing = -1;
        var structural = 0.0;
        foreach (var groupNode in groups)
        {
            if (groupNode is not MappingDataNode group ||
                !group.TryGet<SequenceDataNode>("entities", out var entities))
                continue;

            foreach (var entityNode in entities)
            {
                if (entityNode is not MappingDataNode entity ||
                    !entity.TryGet<SequenceDataNode>("components", out var components))
                    continue;

                foreach (var componentNode in components)
                {
                    if (componentNode is not MappingDataNode component ||
                        !TryGetString(component, "type", out var type) ||
                        !IsDamageSnapshot(type))
                        continue;

                    if (missing < 0 && component.TryGet<ValueDataNode>("missingParts", out var missingNode) &&
                        int.TryParse(missingNode.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                        missing = parsed;

                    if (component.TryGet<ValueDataNode>("structuralDamage", out var structuralNode) &&
                        double.TryParse(structuralNode.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                        structural += value;
                }
            }
        }

        if (missing >= 0)
            return missing;
        return (int) Math.Round(structural / StructuralDamagePerPart);
    }

    private static double GetNodeDamage(DataNode node)
    {
        switch (node)
        {
            case MappingDataNode mapping:
                var mappingTotal = 0.0;
                foreach (var (_, child) in mapping.Children)
                    mappingTotal += GetNodeDamage(child);
                return mappingTotal;
            case SequenceDataNode sequence:
                var sequenceTotal = 0.0;
                foreach (var child in sequence)
                    sequenceTotal += GetNodeDamage(child);
                return sequenceTotal;
            case ValueDataNode value:
                return double.TryParse(value.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount)
                    ? amount
                    : 0;
            default:
                return 0;
        }
    }

    internal bool TryRepairStoredShip(ResPath path, VesselPrototype? vessel = null)
    {
        if (vessel != null)
            return _shipyard.TryRepairStored(path, vessel);

        return TryRepairSnapshot(_resources, path, _sawmill);
    }

    internal static bool TryRepairSnapshot(IResourceManager resources, ResPath path, ISawmill? log = null)
    {
        try
        {
            if (ReadSnapshot(resources, path, log) is not { } root || !RemoveDamageSnapshot(root))
                return false;

            return SaveSnapshot(resources, path, root, log);
        }
        catch (Exception e)
        {
            log?.Error($"Failed to repair stored ship {path}: {e}");
            return false;
        }
    }

    private bool SaveSnapshot(ResPath path, MappingDataNode root) => SaveSnapshot(_resources, path, root, _sawmill);

    internal static bool SaveSnapshot(IResourceManager resources, ResPath path, MappingDataNode root, ISawmill? log = null)
    {
        var files = resources.UserData;
        try
        {
            var temp = new ResPath($"{path}.tmp");
            var backup = new ResPath($"{path}.bak");
            using (var writer = files.OpenWriteText(temp))
                root.Write(writer);

            if (files.Exists(backup))
                files.Delete(backup);
            if (files.Exists(path))
                files.Rename(path, backup);

            try
            {
                files.Rename(temp, path);
            }
            catch
            {
                if (files.Exists(backup) && !files.Exists(path))
                    files.Rename(backup, path);
                throw;
            }

            // Once the rename succeeds, cleanup must not trigger a refund.
            try
            {
                if (files.Exists(backup))
                    files.Delete(backup);
            }
            catch (Exception cleanup)
            {
                log?.Warning($"Failed to clean up {backup}: {cleanup}");
            }
            return true;
        }
        catch (Exception e)
        {
            log?.Error($"Failed to save stored ship {path}: {e}");
            return false;
        }
    }

    internal static bool RemoveDamageSnapshot(MappingDataNode root)
    {
        if (!root.TryGet<SequenceDataNode>("entities", out var groups))
            return false;

        var removed = false;
        foreach (var groupNode in groups)
        {
            if (groupNode is not MappingDataNode group ||
                !group.TryGet<SequenceDataNode>("entities", out var entities))
                continue;

            foreach (var entityNode in entities)
            {
                if (entityNode is not MappingDataNode entity ||
                    !entity.TryGet<SequenceDataNode>("components", out var components))
                    continue;

                for (var i = components.Count - 1; i >= 0; i--)
                {
                    if (components[i] is MappingDataNode component &&
                        TryGetString(component, "type", out var type) &&
                        IsDamageSnapshot(type))
                    {
                        components.RemoveAt(i);
                        removed = true;
                    }
                }
            }
        }

        return removed;
    }

    private static bool TryGetString(MappingDataNode mapping, string key, out string value)
    {
        if (mapping.TryGet<ValueDataNode>(key, out var node))
        {
            value = node.Value;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static bool IsDamageSnapshot(string type) =>
        type == DamageSnapshotComponent || type == SyntheticSnapshotComponent;
}
