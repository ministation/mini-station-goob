// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Mind.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.Map.Events;
using Robust.Shared.Player;

namespace Content.Shared.Item.ItemToggle;

/// <summary>
/// Handles <see cref="ComponentTogglerComponent"/> component manipulation.
/// </summary>
public sealed class ComponentTogglerSystem : EntitySystem
{
    private readonly List<(EntityUid Toggler, EntityUid Target)> _prunedTargets = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ComponentTogglerComponent, ItemToggledEvent>(OnToggled);
        SubscribeLocalEvent<BeforeSerializationEvent>(OnBeforeSerialization); // Goob - don't serialize a target the save skips
        SubscribeLocalEvent<AfterSerializationEvent>(OnAfterSerialization);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        // AfterSerializationEvent is not raised when serialization throws, so restore on the next tick as a safety net.
        RestorePrunedTargets();
    }

    private void OnToggled(Entity<ComponentTogglerComponent> ent, ref ItemToggledEvent args)
    {
        ToggleComponent(ent, args.Activated);
    }

    // Goob - a toggler must not serialize a target the save skips (deleted, non-savable, outside the saved tree or
    // crew excluded from ship saves), otherwise entity_serializer logs "Encountered a reference to a deleted entity"
    // or writes "invalid". Prune the reference only for the save and restore it afterwards so a live toggle can
    // still remove its components from the target.
    private void OnBeforeSerialization(BeforeSerializationEvent ev)
    {
        RestorePrunedTargets();
        var excludeCrew = ev.Category == FileCategory.Grid;

        var query = EntityQueryEnumerator<ComponentTogglerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out _))
        {
            if (comp.Target is not { } target ||
                !IsSaved(uid, ev.Entities, excludeCrew) ||
                IsSaved(target, ev.Entities, excludeCrew))
                continue;

            comp.Target = null;
            if (!TerminatingOrDeleted(target))
                _prunedTargets.Add((uid, target));
        }
    }

    private void OnAfterSerialization(AfterSerializationEvent ev)
    {
        RestorePrunedTargets();
    }

    private void RestorePrunedTargets()
    {
        if (_prunedTargets.Count == 0)
            return;

        foreach (var (uid, target) in _prunedTargets)
        {
            if (!TryComp(uid, out ComponentTogglerComponent? comp) ||
                comp.Target != null ||
                TerminatingOrDeleted(target))
                continue;

            comp.Target = target;
        }

        _prunedTargets.Clear();
    }

    /// <summary>
    /// Whether the entity will be written by the current save: it is savable and is one of the save
    /// roots or one of their transform children.
    /// </summary>
    private bool IsSaved(EntityUid uid, HashSet<EntityUid> roots, bool excludeCrew)
    {
        while (uid.IsValid())
        {
            if (!TryComp(uid, out MetaDataComponent? meta) ||
                meta.EntityLifeStage >= EntityLifeStage.Terminating ||
                meta.EntityPrototype?.MapSavable == false ||
                excludeCrew && IsCrew(uid))
                return false;

            if (roots.Contains(uid))
                return true;

            if (!TryComp(uid, out TransformComponent? xform))
                return false;

            uid = xform.ParentUid;
        }

        return false;
    }

    // Mirrors ShipyardSystem.ExcludeCrew: crew and everything they carry are skipped by ship saves.
    private bool IsCrew(EntityUid uid) =>
        HasComp<ActorComponent>(uid) ||
        TryComp<MindContainerComponent>(uid, out var mind) && (mind.HasMind || mind.LastMindStored != null);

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
