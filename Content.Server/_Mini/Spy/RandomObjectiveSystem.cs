// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.RandomMetadata;
using Content.Shared.Dataset;
using Content.Shared.Objectives.Components;
using Content.Shared.Random.Helpers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Mini.Spy;

public sealed class RandomObjectiveSystem : EntitySystem
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;

    [Dependency] private readonly EntityQuery<RandomObjectiveComponent> _objectiveQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RandomObjectiveComponent, ObjectiveAfterAssignEvent>(OnAfterAssign);
    }

    private void OnAfterAssign(Entity<RandomObjectiveComponent> ent, ref ObjectiveAfterAssignEvent args)
    {
        // Pick a single dataset entry and use it for both the title and the
        // description (via its Fluent .desc attribute). Both are formatted with
        // the same placeholder values, so the two lines always describe the
        // same objective.
        var format = PickUnusedFormat(
            ent.Comp.Formats,
            args.Mind.Objectives);
        ent.Comp.PickedFormat = format;

        var segments = new (string, object)[ent.Comp.Segments.Count];
        for (var i = 0; i < ent.Comp.Segments.Count; i++)
        {
            var segment = ProtoMan.Index(ent.Comp.Segments[i]);
            segments[i] = ($"part{i}", _random.Pick(segment));
        }

        var name = Loc.GetString(format, segments);
        _metaData.SetEntityName(ent, name, args.Meta);

        var description = Loc.GetString($"{format}.desc", segments);
        _metaData.SetEntityDescription(ent, description, args.Meta);
    }

    private string PickUnusedFormat(
        ProtoId<LocalizedDatasetPrototype> formats,
        List<EntityUid> objectives)
    {
        var values = ProtoMan.Index(formats).Values;
        var copy = values.ToList();

        // Look through existing random objectives and try to pick a format that hasn't been used.
        foreach (var obj in objectives)
        {
            if (_objectiveQuery.TryComp(obj, out var comp) && comp.PickedFormat != string.Empty)
                copy.Remove(comp.PickedFormat);
        }

        return copy.Count > 0 ? _random.Pick(copy) : _random.Pick(values);
    }
}
