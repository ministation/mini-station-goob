// SPDX-License-Identifier: AGPL-3.0-or-later

// Adapted from New Frontiers shipyard for Mini Station.
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;
using Robust.Shared.Utility;

namespace Content.Shared._NF.Shipyard.Prototypes;

/// <summary>
/// A shuttle that can be purchased at a shipyard console.
/// </summary>
[Prototype]
public sealed partial class VesselPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<VesselPrototype>))]
    public string[]? Parents { get; private set; }

    [NeverPushInheritance]
    [AbstractDataField]
    public bool Abstract { get; private set; }

    /// <summary>
    /// Vessel name shown in the shipyard menu.
    /// </summary>
    [DataField]
    public string Name = string.Empty;

    /// <summary>
    /// Short description of the vessel.
    /// </summary>
    [DataField]
    public string Description = string.Empty;

    /// <summary>
    /// Price of the vessel in credits, paid from the buyer's personal account.
    /// </summary>
    [DataField(required: true)]
    public int Price;

    /// <summary>
    /// Optional price in telecrystals for consoles that sell vessels for TC.
    /// When zero, the credit price is converted at 1000 credits per TC.
    /// </summary>
    [DataField]
    public int TelecrystalPrice;

    public int GetPrice(bool telecrystals) => !telecrystals
        ? Price
        : TelecrystalPrice > 0 ? TelecrystalPrice : Math.Max(1, (Price + 999) / 1000);

    /// <summary>
    /// Size category of the vessel.
    /// </summary>
    [DataField]
    public VesselSize Category = VesselSize.Small;

    /// <summary>
    /// Shipyard listing this vessel belongs to.
    /// </summary>
    [DataField]
    public VesselGroup Group = VesselGroup.Shipyard;

    /// <summary>
    /// Optional vessel purpose tags, kept for YAML compatibility with Frontier.
    /// </summary>
    [DataField("class")]
    public List<VesselClass> Classes = new();

    /// <summary>
    /// Optional engine tags, kept for YAML compatibility with Frontier.
    /// </summary>
    [DataField("engine")]
    public List<VesselEngine> Engines = new();

    /// <summary>
    /// Relative path to the shuttle grid file, e.g. /Maps/_NF/Shuttles/comet.yml
    /// </summary>
    [DataField(required: true)]
    public ResPath ShuttlePath = default!;

    /// <summary>
    /// Components added to the spawned shuttle grid after loading (IFF and similar).
    /// </summary>
    [DataField]
    [AlwaysPushInheritance]
    public ComponentRegistry AddComponents { get; set; } = new();
}

public enum VesselSize : byte
{
    Micro,
    Small,
    Medium,
    Large,
}

public enum VesselGroup : byte
{
    Shipyard,
    Scrap,
    Sr,
    Expedition,
    Security,
    Syndicate,
    Custom,
    BlackMarket,
}

// Values mirror Frontier's VesselClass so copied vessel definitions parse as-is.
public enum VesselClass : byte
{
    All,
    Capital,
    Detainment,
    Detective,
    Fighter,
    Patrol,
    Pursuit,
    Expedition,
    Scrapyard,
    Salvage,
    Science,
    Cargo,
    Chemistry,
    Botany,
    Engineering,
    Atmospherics,
    Mercenary,
    Medical,
    Civilian,
    Kitchen,
    Syndicate,
    Pirate,
}

// Values mirror Frontier's VesselEngine so copied vessel definitions parse as-is.
public enum VesselEngine : byte
{
    All,
    AME,
    TEG,
    Supermatter,
    Tesla,
    Singularity,
    Thermoelectric,
    Solar,
    RTG,
    APU,
    Welding,
    Plasma,
    Uranium,
    Bananium,
}
