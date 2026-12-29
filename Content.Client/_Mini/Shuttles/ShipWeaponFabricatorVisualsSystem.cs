// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Shuttles.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._Mini.Shuttles;

public sealed class ShipWeaponFabricatorVisualsSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<ShipWeaponFabricatorComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var machine, out var sprite))
        {
            if (machine.FabricationDuration <= 0f)
                continue;

            // The gauge spans one second of RSI time. The part travels at belt speed for the last three seconds.
            var remaining = (float) (machine.FabricationEndTime - _timing.CurTime).TotalSeconds;
            var progress = Math.Clamp(1f - remaining / machine.FabricationDuration, 0f, 1f);
            _sprite.LayerSetAutoAnimated((uid, sprite), "progress", false);
            _sprite.LayerSetAnimationTime((uid, sprite), "progress", progress);
            _sprite.LayerSetAutoAnimated((uid, sprite), "workpiece", false);
            _sprite.LayerSetAnimationTime((uid, sprite), "workpiece", Math.Clamp(3f - remaining, 0f, 3f));
        }
    }
}
