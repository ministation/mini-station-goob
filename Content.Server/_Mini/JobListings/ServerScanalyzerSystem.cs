// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Objectives.Components;
using Content.Server.Objectives.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Objectives.Components;
using Content.Shared.Popups;
using Content.Shared.Trigger.Components.Effects;
using Content.Shared._Mini.JobListings;

namespace Content.Server._Mini.JobListings;

public sealed partial class ServerScanalyzerSystem : ScanalyzerSystem
{
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    /// <summary>
    /// Первый агент уже просканировал финальный контракт в этом раунде.
    /// </summary>
    private bool _finalContractCalled;

    [SubscribeLocalEvent(after: [typeof(StealConditionSystem)])]
    private void OnGetProgress(Entity<StealConditionRequireScanComponent> ent, ref ObjectiveGetProgressEvent args)
    {
        args.Progress = 0.0f;
        if (!TryComp<StealConditionComponent>(ent, out var stealComp))
            return;

        var groupId = stealComp.StealGroup;
        if (string.IsNullOrEmpty(groupId.Id))
        {
            Log.Error($"Steal Objective {ToPrettyString(ent)}'s StealGroup field was null.");
            return;
        }

        if (IsScanned((args.MindId, args.Mind), groupId))
            args.Progress = 1.0f;
    }

    [SubscribeLocalEvent]
    private void OnToolSpawned(Entity<ScanalyzerComponent> ent, ref SideJobToolSpawnedEvent args)
    {
        if (!TryComp<StealConditionComponent>(args.Objective, out var objComp))
            return;

        ent.Comp.StealTarget ??= objComp.StealGroup;
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _finalContractCalled = false;
    }

    [SubscribeLocalEvent]
    private void OnScanFinished(Entity<AddGameRuleOnTriggerComponent> ent, ref ScanalyzerScanFinishedEvent args)
    {
        if (ent.Comp.OnlyOnce)
            _finalContractCalled = true;
    }

    protected override bool CanCompleteScan(Entity<ScanalyzerComponent> ent, EntityUid user)
    {
        // Отряд вызывается только один раз за раунд, первым агентом.
        // Второй агент не должен получить прогресс по финальному контракту.
        if (!_finalContractCalled || !TryComp<AddGameRuleOnTriggerComponent>(ent, out var ruleTrigger) || !ruleTrigger.OnlyOnce)
            return true;

        _popup.PopupEntity(Loc.GetString("scanalyzer-popup-outbid"), user, user, PopupType.MediumCaution);

        return false;
    }
}
