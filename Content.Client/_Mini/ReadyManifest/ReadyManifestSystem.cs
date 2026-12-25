// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini.ReadyManifest;

namespace Content.Client._Mini.ReadyManifest;

public sealed class ReadyManifestSystem : EntitySystem
{
    public void RequestReadyManifest()
    {
        RaiseNetworkEvent(new RequestReadyManifestMessage());
    }
}
