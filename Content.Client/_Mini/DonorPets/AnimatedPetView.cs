// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client._Mini.DonorPets;

/// <summary>
/// Pet preview that shows the sprite in large and plays its walking animation instead of the static icon.
/// </summary>
public sealed class AnimatedPetView : EntityPrototypeView
{
    private static readonly string[] AnimatedStates = { "moving", "snake-moving" };

    public AnimatedPetView()
    {
        Stretch = StretchMode.Fill;
        OverrideDirection = Direction.South;
    }

    public void SetAnimatedPrototype(EntProtoId? proto)
    {
        SetPrototype(proto);
        ApplyAnimatedState();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        ApplyAnimatedState();
    }

    private void ApplyAnimatedState()
    {
        if (SpriteSystem == null || Entity is not { } entity)
            return;

        var sprite = entity.Comp1;
        for (var i = 0; i < sprite.LayerData.Count; i++)
        {
            var rsi = SpriteSystem.LayerGetEffectiveRsi((entity.Owner, sprite), i);
            if (rsi == null)
                continue;

            foreach (var state in AnimatedStates)
            {
                if (!rsi.TryGetState(state, out _))
                    continue;

                SpriteSystem.LayerSetRsiState((entity.Owner, sprite), i, state);
                break;
            }
        }
    }
}
