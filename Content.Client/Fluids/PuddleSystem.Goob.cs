// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.IconSmoothing;
using Content.Shared._ES.Fluids;
using Content.Shared.Fluids;
using Content.Shared.Random.Helpers;
using Robust.Client.GameObjects;
using Robust.Shared.Random;

namespace Content.Client.Fluids;

public sealed partial class PuddleSystem
{
    [Dependency] private readonly IconSmoothSystem _iconSmooth = default!;

    private readonly IRobustRandom _puddleRandom = new RobustRandom();

    private void UpdatePuddleSprite(Entity<SpriteComponent> ent, float volume, IReadOnlyDictionary<Enum, object> appearanceData)
    {
        // CorvaxGoob: footprints are disabled in this fork (FootprintComponent is commented out),
        // so the upstream footprint early-return is intentionally omitted here.

        var spriteSetId = DefaultPuddleSpriteSet;
        if (appearanceData.TryGetValue(PuddleVisuals.SpriteSet, out var spriteSetObj) && spriteSetObj is string spriteSetString)
            spriteSetId = spriteSetString;

        if (!ProtoMan.TryIndex(spriteSetId, out var spriteSet) && !ProtoMan.TryIndex(DefaultPuddleSpriteSet, out spriteSet))
            return;

        var (sprites, size, suffix) = volume switch
        {
            < LowThreshold => (spriteSet.SmallSprites, 0, "a"),
            < MediumThreshold => (spriteSet.MediumSprites, 1, "b"),
            _ => (spriteSet.LargeSprites, 2, "0"),
        };

        if (sprites.Count > 0)
        {
            _puddleRandom.SetSeed(SharedRandomExtensions.HashCodeCombine(GetNetEntity(ent).Id, size));
            _sprite.LayerSetSprite(ent.AsNullable(), 0, _puddleRandom.Pick(sprites));
        }

        if (TryComp<IconSmoothComponent>(ent.Owner, out var smooth))
        {
            // Big puddles connect to neighbouring big puddles through cardinal icon smoothing.
            var large = volume >= MediumThreshold;
            _sprite.LayerSetRsiState(ent.AsNullable(), 0, $"{smooth.StateBase}{suffix}");
            _iconSmooth.SetEnabled(ent.Owner, large, smooth);
            if (large)
                _iconSmooth.DirtyNeighbours(ent.Owner, smooth);
        }

        var baseColor = spriteSet.BaseColor;

        if (spriteSet.Recolor && appearanceData.TryGetValue(PuddleVisuals.SolutionColor, out var colorObj))
            _sprite.SetColor(ent.AsNullable(), (Color) colorObj * baseColor);
        else
            _sprite.SetColor(ent.AsNullable(), baseColor);
    }
}
