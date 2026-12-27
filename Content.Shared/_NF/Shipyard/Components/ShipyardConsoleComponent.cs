// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._NF.Shipyard.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class ShipyardConsoleComponent : Component
{
    /// <summary>
    /// Vessel groups offered by this console.
    /// </summary>
    [DataField]
    public List<VesselGroup> Groups = new() { VesselGroup.Shipyard };

    /// <summary>
    /// Charge telecrystals from the Taipan bank instead of credits.
    /// </summary>
    [DataField]
    public bool Telecrystals;

    [DataField]
    public SoundSpecifier ConfirmSound = new SoundPathSpecifier("/Audio/Effects/Cargo/ping.ogg");

    [DataField]
    public SoundSpecifier ErrorSound = new SoundPathSpecifier("/Audio/Effects/Cargo/buzz_sigh.ogg");

    /// <summary>
    /// Minimum delay between purchase attempts, prevents accidental double purchases.
    /// </summary>
    [DataField]
    public TimeSpan PurchaseCooldown = TimeSpan.FromSeconds(2);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPurchaseTime = TimeSpan.Zero;

    /// <summary>
    /// Minimum delay between repair attempts; rebuilding missing parts loads the vessel blueprint.
    /// </summary>
    [DataField]
    public TimeSpan RepairCooldown = TimeSpan.FromSeconds(8);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextRepairTime = TimeSpan.Zero;
}
