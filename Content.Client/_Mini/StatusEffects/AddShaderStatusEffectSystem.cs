// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Graphics;
using Content.Shared._Mini.StatusEffects;
using Content.Shared.StatusEffectNew;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._Mini.StatusEffects;

/// <summary>
/// Applies a post shader to the target while the status effect is active, used by the medusa egg.
/// </summary>
public sealed partial class AddShaderStatusEffectSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    [SubscribeLocalEvent]
    private void OnApplied(Entity<AddShaderStatusEffectComponent> ent, ref StatusEffectAppliedEvent args)
    {
        if (!TryComp<SpriteComponent>(args.Target, out var sprite))
            return;

        var id = ent.Comp.Shader;
        var shader = ProtoMan.Index<ShaderPrototype>(id).Instance();
        _sprite.SetPostShader((args.Target, sprite), new SpriteComponent.PostShaderArgs(id, shader)
        {
            Before = ContentPostShaderIds.BeforeOutlines,
        });
    }

    [SubscribeLocalEvent]
    private void OnRemoved(Entity<AddShaderStatusEffectComponent> ent, ref StatusEffectRemovedEvent args)
    {
        if (TerminatingOrDeleted(args.Target))
            return;

        if (!TryComp<SpriteComponent>(args.Target, out var sprite))
            return;

        _sprite.RemovePostShader((args.Target, sprite), ent.Comp.Shader);
    }
}
