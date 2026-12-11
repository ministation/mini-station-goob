// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Objectives.Components;
using Content.Server.Objectives.Systems;
using Content.Shared.Chat;
using Content.Shared.Objectives.Components;
using Content.Shared.Popups;
using Content.Shared.Trigger.Components.Effects;
using Content.Shared._Mini.JobListings;
using Robust.Shared.Player;

namespace Content.Server._Mini.JobListings;

public sealed partial class ServerScanalyzerSystem : ScanalyzerSystem
{
    [Dependency] private readonly IChatManager _chat = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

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

    protected override bool CanCompleteScan(Entity<ScanalyzerComponent> ent, EntityUid user)
    {
        // Если триггер этого устройства запускает правило «только один раз за раунд»,
        // а оно уже запущено — сканирование больше ничего не даст.
        // Так второй агент не получит прогресс по финальному контракту.
        if (!TryComp<AddGameRuleOnTriggerComponent>(ent, out var ruleTrigger) || !ruleTrigger.OnlyOnce)
            return true;

        var ruleId = ruleTrigger.GameRule.Id;
        if (!_ticker.AllPreviousGameRules.Any(p => p.Item2 == ruleId))
            return true;

        // Сообщаем агенту, что его опередили.
        var msg = Loc.GetString("scanalyzer-popup-outbid");
        var wrapped = Loc.GetString("chat-manager-server-wrap-message", ("message", msg));
        if (TryComp<ActorComponent>(user, out var actor))
        {
            _chat.ChatMessageToOne(ChatChannel.Server, msg, wrapped, ent.Owner,
                false, actor.PlayerSession.Channel, Color.OrangeRed);
        }

        _popup.PopupEntity(msg, user, user, PopupType.MediumCaution);

        return false;
    }
}
