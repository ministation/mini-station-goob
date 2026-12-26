using Robust.Shared.GameStates;

namespace Content.Shared._Mono.SpaceArtillery;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShipWeaponProjectileComponent : Component
{
    [AutoNetworkedField]
    public NetEntity? LaunchGrid;
}
