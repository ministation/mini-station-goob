// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Antag;
using Content.Server.Antag.Components;
using Content.Server.GameTicking.Rules;
using Content.Server.GameTicking.Rules.Components;
using Content.Shared.GameTicking.Components;
using Content.Shared.Roles;
using Robust.Server.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.Nukeops;

/// <summary>
/// Mini: задаёт число ядерных оперативников по онлайну.
/// Отдельная система, потому что GameRuleStartedEvent уже слушает базовый GameRuleSystem,
/// а повторная подписка на тот же компонент и событие запрещена.
/// </summary>
public sealed class NukeopsScalingSystem : EntitySystem
{
    [Dependency] private readonly AntagSelectionSystem _antag = default!;
    [Dependency] private readonly IPlayerManager _playerManager = default!;

    private static readonly ProtoId<AntagPrototype> NukeopsCommanderRole = "NukeopsCommander";
    private static readonly ProtoId<AntagPrototype> NukeopsMedicRole = "NukeopsMedic";
    private static readonly ProtoId<AntagPrototype> NukeopsOperativeRole = "Nukeops";

    public override void Initialize()
    {
        base.Initialize();

        // Обязательно до AntagSelectionSystem, иначе он выберет антагонистов по старым значениям.
        SubscribeLocalEvent<GameRuleStartedEvent>(OnRuleStarted, before: new[] { typeof(AntagSelectionSystem) });
    }

    private void OnRuleStarted(ref GameRuleStartedEvent args)
    {
        if (!TryComp<NukeopsRuleComponent>(args.RuleEntity, out var rule)
            || !TryComp<AntagSelectionComponent>(args.RuleEntity, out var selection))
            return;

        var online = _antag.GetTotalPlayerCount(_playerManager.Sessions);
        var total = NukeopsRuleSystem.GetOperativeCount(online, rule);
        var commander = Math.Min(total, 1);
        var medic = total >= 2 ? 1 : 0;
        var operatives = Math.Max(total - 2, 0);

        for (var i = 0; i < selection.Definitions.Count; i++)
        {
            var def = selection.Definitions[i];
            if (def.PrefRoles.Contains(NukeopsCommanderRole))
                def.Min = def.Max = commander;
            else if (def.PrefRoles.Contains(NukeopsMedicRole))
                def.Min = def.Max = medic;
            else if (def.PrefRoles.Contains(NukeopsOperativeRole))
                def.Min = def.Max = operatives;
            else
                continue;

            selection.Definitions[i] = def;
        }
    }
}
