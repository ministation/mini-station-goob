// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared.FixedPoint;

namespace Content.Shared._Mini.Tools;

/// <summary>
/// Allows an active welding tool to heat the solution inside a chemistry beaker.
/// Shared so both the client and the server load the prototype, but all logic runs on the server:
/// the client never decides when or how much to heat a solution.
/// </summary>
[RegisterComponent]
public sealed partial class WelderHeaterComponent : Component
{
    /// <summary>
    /// Thermal energy in joules added to the solution per use.
    /// The resulting temperature change depends on the volume and heat capacity of the solution.
    /// </summary>
    [DataField]
    public float HeatPerUse = 1000f;

    /// <summary>
    /// Amount of welding fuel consumed per use.
    /// </summary>
    [DataField]
    public FixedPoint2 FuelPerUse = FixedPoint2.New(0.5f);

    /// <summary>
    /// Maximum solution temperature this welder can reach.
    /// </summary>
    [DataField]
    public float MaxTemperature = 500f;

    /// <summary>
    /// Delay between uses, in seconds.
    /// Prevents a player from heating a solution dozens of times in a single tick.
    /// </summary>
    [DataField]
    public float CooldownSeconds = 1f;

    /// <summary>
    /// The moment when this welder can heat a solution again.
    /// </summary>
    public TimeSpan NextUse;
}
