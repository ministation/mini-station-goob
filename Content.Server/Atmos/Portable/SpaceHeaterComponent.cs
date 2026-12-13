// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini.Construction.Prototypes;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Portable.Components;
using Content.Shared.Atmos.Visuals;
using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;

namespace Content.Server.Atmos.Portable;

[RegisterComponent]
public sealed partial class SpaceHeaterComponent : Component
{
    /// <summary>
    ///     Current mode the space heater is in. Possible values : Auto, Heat and Cool
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public SpaceHeaterMode Mode = SpaceHeaterMode.Auto;

    /// <summary>
    ///     The power level the space heater is currently set to. Possible values : Low, Medium, High
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public SpaceHeaterPowerLevel PowerLevel = SpaceHeaterPowerLevel.Medium;

    /// <summary>
    ///     Base maximum target temperature before micro-laser bonuses.
    /// </summary>
    [DataField("maxTemperature"), ViewVariables(VVAccess.ReadWrite)]
    [GuidebookData]
    public float BaseMaxTemperature = Atmospherics.T20C + 20;

    /// <summary>
    ///     Base minimum target temperature before micro-laser bonuses.
    /// </summary>
    [DataField("minTemperature"), ViewVariables(VVAccess.ReadWrite)]
    [GuidebookData]
    public float BaseMinTemperature = Atmospherics.T0C - 10;

    /// <summary>
    ///     Effective maximum target temperature after applying the micro-laser rating.
    /// </summary>
    [ViewVariables]
    public float MaxTemperature = Atmospherics.T20C + 20;

    /// <summary>
    ///     Effective minimum target temperature after applying the micro-laser rating.
    /// </summary>
    [ViewVariables]
    public float MinTemperature = Atmospherics.T0C - 10;

    /// <summary>
    ///     Stock part used to improve heating/cooling power.
    /// </summary>
    [DataField]
    public ProtoId<MachinePartPrototype> MatterBinPart = "MatterBin";

    /// <summary>
    ///     Stock part used to widen the target temperature range.
    /// </summary>
    [DataField]
    public ProtoId<MachinePartPrototype> MicroLaserPart = "MicroLaser";

    /// <summary>
    ///     Heat capacity multiplier per matter bin level above the first.
    /// </summary>
    [DataField]
    public float MatterBinHeatCapacityMultiplier = 1.25f;

    /// <summary>
    ///     How many kelvin the minimum target temperature is lowered per micro-laser level.
    /// </summary>
    [DataField]
    public float MinTemperaturePerMicroLaserTier = 20f;

    /// <summary>
    ///     How many kelvin the maximum target temperature is raised per micro-laser level.
    /// </summary>
    [DataField]
    public float MaxTemperaturePerMicroLaserTier = 100f;

    /// <summary>
    ///     Current matter bin rating, cached when machine parts are refreshed.
    /// </summary>
    [ViewVariables]
    public float MatterBinTier = 1f;

    /// <summary>
    ///     Coefficient of performance. Output power / input power.
    ///     Positive for heaters, negative for freezers.
    /// </summary>
    [DataField("heatingCoefficientOfPerformance")]
    [ViewVariables(VVAccess.ReadWrite)]
    public float HeatingCp = 1f;

    [DataField("coolingCoefficientOfPerformance")]
    [ViewVariables(VVAccess.ReadWrite)]
    public float CoolingCp = -0.9f;

    /// <summary>
    ///     The delta from the target temperature after which the space heater switch mode while in Auto. Value should account for the thermomachine temperature tolerance.
    /// </summary>
    [DataField]
    [ViewVariables(VVAccess.ReadWrite)]
    public float AutoModeSwitchThreshold = 0.8f;

    /// <summary>
    ///     Current electrical power consumption, in watts, of the space heater at medium power level. Passed to the thermomachine component.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float PowerConsumption = 3500f;
}