// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Item.ItemToggle.Components;
using Robust.Shared.Map.Events;

namespace Content.Shared.Item.ItemToggle;

/// <summary>
/// Handles <see cref="ComponentTogglerComponent"/> component manipulation.
/// </summary>
public sealed class ComponentTogglerSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ComponentTogglerComponent, ItemToggledEvent>(OnToggled);
        SubscribeLocalEvent<BeforeSerializationEvent>(OnBeforeSerialization); // Goob - don't serialize a target the save skips
    }

    private void OnToggled(Entity<ComponentTogglerComponent> ent, ref ItemToggledEvent args)
    {
        ToggleComponent(ent, args.Activated);
    }

    // Goob - don't serialize a toggler target that the save skips (deleted or outside the saved tree),
    // otherwise entity_serializer logs "Encountered a reference to a deleted entity" and writes "invalid".
    private void OnBeforeSerialization(BeforeSerializationEvent ev)
    {
        var query = EntityQueryEnumerator<ComponentTogglerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out _))
        {
            if (comp.Target is not { } target ||
                !IsSaved(uid, ev.Entities) ||
                IsSaved(target, ev.Entities))
                continue;

            comp.Target = null;
        }
    }

    /// <summary>
    /// Whether the entity is part of the current save: it is savable and is one of the save roots
    /// or one of their transform children.
    /// </summary>
    private bool IsSaved(EntityUid uid, HashSet<EntityUid> roots)
    {
        while (uid.IsValid())
        {
            if (!TryComp(uid, out MetaDataComponent? meta) ||
                meta.EntityLifeStage >= EntityLifeStage.Terminating ||
                meta.EntityPrototype?.MapSavable == false)
                return false;

            if (roots.Contains(uid))
                return true;

            if (!TryComp(uid, out TransformComponent? xform))
                return false;

            uid = xform.ParentUid;
        }

        return false;
    }

    // Goobstation - Make this system more flexible
    public void ToggleComponent(EntityUid uid, bool activate)
    {
        if (!TryComp<ComponentTogglerComponent>(uid, out var component))
            return;


        if (activate)
        {
            var target = component.Parent ? Transform(uid).ParentUid : uid;

            if (TerminatingOrDeleted(target))
                return;

            component.Target = target;

            EntityManager.AddComponents(target, component.Components);
        }
        else
        {
            if (component.Target == null)
                return;

            if (TerminatingOrDeleted(component.Target.Value))
                return;

            EntityManager.RemoveComponents(component.Target.Value, component.RemoveComponents ?? component.Components);
        }
    }
}
