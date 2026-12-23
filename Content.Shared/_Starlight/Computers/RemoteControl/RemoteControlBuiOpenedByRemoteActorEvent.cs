using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Computers.RemoteControl;

[Serializable, NetSerializable]
public sealed class RemoteControlBuiOpenedByRemoteActorEvent(NetEntity uiEntity, Enum uiKey, NetEntity remoteActor)
    : EntityEventArgs
{
    public readonly NetEntity UiEntity = uiEntity;
    public readonly string UiKey = GetUiKeyIdentifier(uiKey);
    public readonly NetEntity RemoteActor = remoteActor;

    public static string GetUiKeyIdentifier(Enum uiKey)
        => $"{uiKey.GetType().FullName}:{uiKey}";
}
