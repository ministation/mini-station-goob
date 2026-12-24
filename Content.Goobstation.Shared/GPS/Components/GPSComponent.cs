using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared.GPS.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true, true)]
public sealed partial class GPSComponent : Component
{
    [DataField, AutoNetworkedField]
    public string GpsName = "";

    // Runtime UI cache; GpsEntry is not a data definition and cannot be map-serialized.
    [AutoNetworkedField]
    public List<GpsEntry> GpsEntries = new();

    [AutoNetworkedField]
    public NetEntity? TrackedEntity;

    [DataField, AutoNetworkedField]
    public bool InDistress;

    [DataField, AutoNetworkedField]
    public bool Enabled;
}
