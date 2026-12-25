// SPDX-License-Identifier: AGPL-3.0-or-later


using Robust.Shared.Prototypes;
using Content.Shared._Mini.ERT.Prototypes;

namespace Content.Shared._Mini.ERT;

public abstract class SharedErtResponceSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _prototype = default!;

    public override void Initialize()
    {
        base.Initialize();
    }

    public int GetErtPrice(ProtoId<ErtTeamPrototype> protoId)
    {
        if (!_prototype.TryIndex(protoId, out var proto))
            return 0;

        return proto.Price;
    }
}
