// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using System.Runtime.InteropServices;
using Content.Shared._Mono.SpaceArtillery;
using Content.Shared.Projectiles;
using Content.Shared.Shuttles.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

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
    private static readonly SpriteSpecifier.Rsi LinkSprite = new(
        new ResPath("/Textures/_Mini/Structures/Shuttles/harpoon.rsi"), "link");
    private static readonly SpriteSpecifier.Rsi LinkSideSprite = new(
        new ResPath("/Textures/_Mini/Structures/Shuttles/harpoon.rsi"), "link-side");

    private readonly IEntityManager _entManager;
    private readonly SharedTransformSystem _transform;
    private readonly SpriteSystem _sprites;
    private readonly HashSet<EntityUid> _linkedHarpoons = new();
    private readonly List<WorldTextureRect> _faceRects = new();
    private readonly List<WorldTextureRect> _sideRects = new();
    private Texture? _linkTex;
    private Texture? _sideTex;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public ShipHarpoonTetherOverlay(IEntityManager entManager)
    {
        _entManager = entManager;
        _transform = entManager.System<SharedTransformSystem>();
        _sprites = entManager.System<SpriteSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        _linkedHarpoons.Clear();

        // ProjectileComponent.Weapon is networked; ShipHarpoonProjectileComponent is server-only.
        var shots = _entManager.EntityQueryEnumerator<ShipWeaponProjectileComponent, ProjectileComponent, TransformComponent>();
        while (shots.MoveNext(out _, out _, out var projectile, out var xform))
        {
            if (xform.MapID != args.MapId || projectile.Weapon is not { } weapon ||
                !_entManager.TryGetComponent<ShipHarpoonComponent>(weapon, out _) ||
                !_entManager.TryGetComponent<TransformComponent>(weapon, out var launcher) ||
                launcher.MapID != args.MapId)
                continue;

            _linkedHarpoons.Add(weapon);
            // Tail tow ring sits 11.5 px behind the projectile center.
            DrawCable(args.WorldHandle, _transform.GetWorldPosition(launcher), _transform.GetWorldPosition(xform), 11.5f);
        }

        var launchers = _entManager.EntityQueryEnumerator<ShipHarpoonComponent, TransformComponent>();
        while (launchers.MoveNext(out var uid, out _, out var xform))
        {
            // Draw the local launch bolt chain only until the real projectile reaches the client.
            if (xform.MapID != args.MapId || _linkedHarpoons.Contains(uid) ||
                !_entManager.TryGetComponent<SpriteComponent>(uid, out var sprite) ||
                !_sprites.TryGetLayer((uid, sprite), "harpoon-bolt", out var bolt, false) || !bolt.Visible)
                continue;

            var spriteWorld = Matrix3x2.Multiply(sprite.LocalMatrix, _transform.GetWorldMatrix(xform));
            var boltCenter = Vector2.Transform(Vector2.Zero, Matrix3x2.Multiply(bolt.LocalMatrix, spriteWorld));
            // Tail ring hole is 5.5 px behind the bolt layer center.
            DrawCable(args.WorldHandle, _transform.GetWorldPosition(xform), boltCenter, 5.5f);
        }

        var tethers = _entManager.EntityQueryEnumerator<ShipHarpoonTetherComponent, TransformComponent>();
        while (tethers.MoveNext(out _, out var tether, out var grid))
        {
            if (grid.MapID != args.MapId || !_entManager.TryGetComponent<TransformComponent>(tether.SourceHarpoon, out var launcher) ||
                launcher.MapID != args.MapId)
                continue;

            DrawCable(args.WorldHandle, _transform.GetWorldPosition(launcher), _transform.GetWorldPosition(grid), 0f);
        }
    }

    private void DrawCable(DrawingHandleWorld handle, Vector2 from, Vector2 to, float tailPixels)
    {
        var delta = to - from;
        var distance = delta.Length();
        var tail = tailPixels / EyeManager.PixelsPerMeter;
        if (distance <= tail + 0.05f)
            return;

        var dir = delta / distance;
        var length = distance - tail;
        _linkTex ??= _sprites.Frame0(LinkSprite);
        _sideTex ??= _sprites.Frame0(LinkSideSprite);

        // Links are 10x12 px and overlap at a 6.5 px pitch so they interlock.
        var pitch = 6.5f / EyeManager.PixelsPerMeter;
        var count = Math.Max(1, (int) MathF.Round(length / pitch));
        var step = length / count;
        var halfW = _linkTex.Width / (2f * EyeManager.PixelsPerMeter);
        var halfH = _linkTex.Height / (2f * EyeManager.PixelsPerMeter);
        var angle = new Angle(Math.Atan2(-dir.X, dir.Y));

        _faceRects.Clear();
        _sideRects.Clear();
        for (var i = 0; i < count; i++)
        {
            var center = from + dir * ((i + 0.5f) * step);
            var box = new Box2(center.X - halfW, center.Y - halfH, center.X + halfW, center.Y + halfH);
            var rect = new WorldTextureRect(new Box2Rotated(box, angle, center));
            if (i % 2 == 0)
                _faceRects.Add(rect);
            else
                _sideRects.Add(rect);
        }

        handle.DrawTextureRects(_sideTex, CollectionsMarshal.AsSpan(_sideRects));
        handle.DrawTextureRects(_linkTex, CollectionsMarshal.AsSpan(_faceRects));
    }
}
