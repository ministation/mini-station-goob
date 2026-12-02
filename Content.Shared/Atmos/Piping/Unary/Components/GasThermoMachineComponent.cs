// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini.Construction.Prototypes;
using Content.Shared.Atmos;
using Content.Shared.Guidebook;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Atmos.Piping.Unary.Components
{
    [RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
    public sealed partial class GasThermoMachineComponent : Component
    {
        [DataField("inlet")]
        public string InletName = "pipe";

        /// <summary>
        ///     Base electrical power consumption, in watts, before stock part bonuses.
        ///     Increasing power increases the ability of the thermomachine to heat or cool air.
        /// </summary>
        [DataField("heatCapacity")]
        [GuidebookData]
        public float BaseHeatCapacity = 5000;

        /// <summary>
        ///     Effective electrical power consumption after applying the matter bin rating.
        /// </summary>
        [ViewVariables]
        public float HeatCapacity = 5000;

        [DataField, AutoNetworkedField]
        public float TargetTemperature = Atmospherics.T20C;

        /// <summary>
        ///     Tolerance for temperature setpoint hysteresis.
        /// </summary>
        [GuidebookData]
        [DataField, ViewVariables(VVAccess.ReadOnly)]
        public float TemperatureTolerance = 2f;

        /// <summary>
        ///     Implements setpoint hysteresis to prevent heater from rapidly cycling on and off at setpoint.
        ///     If true, add Sign(Cp)*TemperatureTolerance to the temperature setpoint.
        /// </summary>
        [ViewVariables(VVAccess.ReadOnly)]
        public bool HysteresisState;

        /// <summary>
        ///     Coefficient of performance. Output power / input power.
        ///     Positive for heaters, negative for freezers.
        /// </summary>
        [DataField("coefficientOfPerformance")]
        public float Cp = 0.9f; // output power / input power, positive is heat

        /// <summary>
        ///     Base minimum temperature before micro-laser bonuses.
        /// </summary>
        [DataField("minTemperature")]
        [GuidebookData]
        public float BaseMinTemperature = 73.15f;

        /// <summary>
        ///     Base maximum temperature before micro-laser bonuses.
        /// </summary>
        [DataField("maxTemperature")]
        [GuidebookData]
        public float BaseMaxTemperature = 593.15f;

        /// <summary>
        ///     Effective minimum temperature after applying the micro-laser rating.
        /// </summary>
        [AutoNetworkedField]
        public float MinTemperature = 73.15f;

        /// <summary>
        ///     Effective maximum temperature after applying the micro-laser rating.
        /// </summary>
        [AutoNetworkedField]
        public float MaxTemperature = 593.15f;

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
        /// Last amount of energy added/removed from the attached pipe network
        /// </summary>
        [DataField]
        public float LastEnergyDelta;

        /// <summary>
        /// An percentage of the energy change that is leaked into the surrounding environment rather than the inlet pipe.
        /// </summary>
        [DataField]
		[GuidebookData]
       	public float EnergyLeakPercentage;

        /// <summary>
        /// If true, heat is exclusively exchanged with the local atmosphere instead of the inlet pipe air
        /// </summary>
        [DataField]
        public bool Atmospheric;
    }
}