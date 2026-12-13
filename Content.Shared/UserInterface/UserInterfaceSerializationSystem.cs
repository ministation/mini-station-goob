// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Events;

namespace Content.Shared.UserInterface;

/// <summary>
/// Closes interfaces whose actors will not be part of an entity save.
/// Actors are stored in <see cref="UserInterfaceComponent.Actors"/> as entity references; a
/// non-savable actor (player mobs and ghosts use "save: false") would be written into the file as
/// an invalid reference and make entity_serializer log
/// "Encountered a reference to a missing entity".
/// <see cref="Follower.FollowerSystem"/> drops non-savable followers on save the same way.
/// </summary>
public sealed class UserInterfaceSerializationSystem : EntitySystem
{
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BeforeSerializationEvent>(OnBeforeSerialization);
    }

    private void OnBeforeSerialization(BeforeSerializationEvent ev)
    {
        var query = AllEntityQuery<UserInterfaceComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var ui, out _))
        {
            if (ui.Actors.Count == 0 || !IsSaved(uid, ev.Entities))
                continue;

            foreach (var (key, actors) in ui.Actors.ToArray())
            {
                foreach (var actor in actors.ToArray())
                {
                    if (IsSaved(actor, ev.Entities) && TryComp(actor, out MetaDataComponent? meta) && meta.EntityPrototype?.MapSavable != false)
                        continue;

                    _ui.CloseUi(uid, key, actor);
                }
            }
        }
    }

    /// <summary>
    /// Whether the entity is one of the roots of the save or one of their transform children.
    /// </summary>
    private bool IsSaved(EntityUid uid, HashSet<EntityUid> roots)
    {
        while (uid.IsValid())
        {
            if (roots.Contains(uid))
                return true;

            if (!TryComp(uid, out TransformComponent? xform))
                return false;

            uid = xform.ParentUid;
        }

        return false;
    }
}
