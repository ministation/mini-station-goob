// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared.Shuttles.Components;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Maths;

namespace Content.Client.Shuttles;

public sealed class ShipHarpoonTetherSystem : EntitySystem
{
    [Dependency] private readonly IOverlayManager _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay.AddOverlay(new ShipHarpoonTetherOverlay(EntityManager));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlay.RemoveOverlay<ShipHarpoonTetherOverlay>();
    }
}

public sealed class ShipHarpoonTetherOverlay : Overlay
{
    private static readonly Color OuterColor = Color.FromHex("#20242C");
    private static readonly Color CoreColor = Color.FromHex("#B8C4D4");

    private readonly IEntityManager _entManager;
    private readonly SharedTransformSystem _transform;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public ShipHarpoonTetherOverlay(IEntityManager entManager)
    {
        _entManager = entManager;
        _transform = entManager.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var query = _entManager.EntityQueryEnumerator<ShipHarpoonTetherComponent>();
        while (query.MoveNext(out var targetGrid, out var tether))
        {
            if (!_entManager.EntityExists(tether.SourceHarpoon) ||
                !_entManager.TryGetComponent<TransformComponent>(tether.SourceHarpoon, out var harpoonXform) ||
                !_entManager.TryGetComponent<TransformComponent>(targetGrid, out var targetXform) ||
                harpoonXform.MapID != args.MapId || targetXform.MapID != args.MapId)
                continue;

            var from = _transform.GetWorldPosition(harpoonXform);
            var to = _transform.GetWorldPosition(targetXform);
            var delta = to - from;
            if (delta.LengthSquared() < 0.01f)
                continue;

            var dir = delta.Normalized();
            var side = new Vector2(-dir.Y, dir.X) * 0.06f;
            handle.DrawLine(from - side, to - side, OuterColor);
            handle.DrawLine(from + side, to + side, OuterColor);
            handle.DrawLine(from, to, CoreColor);
        }
    }
}
