// SPDX-License-Identifier: LicenseRef-tgstation-1.0

using Content.Shared._Mini.ReadyManifest;

namespace Content.Client._Mini.ReadyManifest;

public sealed class ReadyManifestSystem : EntitySystem
{
    public void RequestReadyManifest()
    {
        RaiseNetworkEvent(new RequestReadyManifestMessage());
    }
}
