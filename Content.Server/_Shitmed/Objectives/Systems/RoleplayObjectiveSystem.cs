// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Shitmed.Objectives.Components;
using Content.Server.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Objectives.Components;

namespace Content.Server._Shitmed.Objectives.Systems;

public sealed class RoleplayObjectiveSystem : EntitySystem
{
    [Dependency] private readonly GameTicker _gameTicker = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoleplayObjectiveComponent, ObjectiveGetProgressEvent>(OnRoleplayGetProgress);
    }

    private void OnRoleplayGetProgress(Entity<RoleplayObjectiveComponent> ent, ref ObjectiveGetProgressEvent args)
    {
        // Roleplay prompts are freeform, so they count as completed once the round ends
        // (this keeps them from blocking greentext). During the round they report their
        // configured progress, which spy prompts set to 0 to avoid a bogus 100% bar.
        args.Progress = _gameTicker.RunLevel == GameRunLevel.PostRound ? 1f : ent.Comp.Progress;
    }
}