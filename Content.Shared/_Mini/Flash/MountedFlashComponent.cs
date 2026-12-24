// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Trigger.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Mini.Flash;

/// <summary>
/// A wall-mounted flashbulb device that flashes everyone in a small area when triggered.
/// The actual flash effect is handled by <see cref="Content.Shared.Trigger.Components.Effects.FlashOnTriggerComponent"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MountedFlashComponent : Component
{
    /// <summary>
    /// How long the glow sprite and point light stay on after a flash.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan FlashingTime = TimeSpan.FromSeconds(0.45);

    /// <summary>
    /// Whether the device has to be powered to flash.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool RequiresPower = true;

    /// <summary>
    /// Trigger keys that activate this device.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<string> KeysIn = new() { TriggerSystem.DefaultTriggerKey };
}

/// <summary>
/// Marks a mounted flash as currently flashing so its visuals can be reset.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ActiveMountedFlashComponent : Component
{
    /// <summary>
    /// Time at which the visual flash ends.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    [AutoNetworkedField, AutoPausedField]
    public TimeSpan ActiveUntil = TimeSpan.Zero;
}
