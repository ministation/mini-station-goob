using Content.Shared.Power.EntitySystems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Tag;
using Content.Shared.Wall;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client.Silicons.StationAi;

public sealed partial class StationAiOverlay
{
    private static readonly ProtoId<ShaderPrototype> AiMachineViewShader = "AiMachineView";

    private readonly HashSet<Entity<StationAiWhitelistComponent>> _aiMachineViewCandidates = new();
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private readonly HashSet<Entity<TagComponent>> _wallCandidates = new();

    public bool IsTileVisible(EntityUid gridUid, Vector2i tile)
    {
        return gridUid == _lastGridUid && _visibleTiles.Contains(tile);
    }

    /// <summary>
    /// Draws walls behind powered machines without granting camera coverage or interaction access.
    /// </summary>
    private void DrawAiMachineView(in OverlayDrawArgs args, DrawingHandleWorld worldHandle, EntityUid gridUid, MapGridComponent grid)
    {
        var eye = args.Viewport.Eye;

        if (eye == null)
            return;

        var lookup = _entManager.System<EntityLookupSystem>();
        var power = _entManager.System<SharedPowerReceiverSystem>();
        var sprites = _entManager.System<SpriteSystem>();
        var xforms = _entManager.System<SharedTransformSystem>();
        var maps = _entManager.System<SharedMapSystem>();

        var tags = _entManager.System<TagSystem>();
        var shader = _proto.Index(AiMachineViewShader).Instance();
        const LookupFlags flags = LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Approximate;

        _wallCandidates.Clear();
        lookup.GetEntitiesIntersecting(args.MapId, args.WorldBounds, _wallCandidates, flags);
        foreach (var wall in _wallCandidates)
        {
            if (tags.HasTag(wall.Comp, WallTag))
                DrawHiddenSprite(wall.Owner, wall: true);
        }

        _aiMachineViewCandidates.Clear();
        lookup.GetEntitiesIntersecting(args.MapId, args.WorldBounds, _aiMachineViewCandidates, flags);
        foreach (var ent in _aiMachineViewCandidates)
        {
            if (ent.Comp.Enabled && power.IsPowered(ent.Owner))
                DrawHiddenSprite(ent.Owner, wall: false);
        }

        void DrawHiddenSprite(EntityUid uid, bool wall)
        {
            if (!_entManager.TryGetComponent<TransformComponent>(uid, out var entXform)
                || entXform.GridUid != gridUid
                || (!entXform.Anchored && (wall || !_entManager.HasComponent<WallMountComponent>(uid))))
                return;

            var tile = maps.LocalToTile(gridUid, grid, entXform.Coordinates);
            if (_visibleTiles.Contains(tile))
                return;

            if (!_entManager.TryGetComponent<SpriteComponent>(uid, out var sprite) || !sprite.Visible)
                return;

            var (worldPos, worldRot) = xforms.GetWorldPositionRotation(entXform);

            worldHandle.UseShader(shader);
            sprites.RenderSprite((uid, sprite), worldHandle, eye.Rotation, worldRot, worldPos);
        }
    }
}
