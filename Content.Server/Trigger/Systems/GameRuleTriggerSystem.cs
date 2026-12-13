using Content.Server.Administration.Logs;
using Content.Server.GameTicking;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Trigger;
using Content.Shared.Trigger.Components.Effects;
using System.Collections.Generic;

namespace Content.Server.Trigger.Systems;

/// <summary>
/// Trigger system for game rules.
/// </summary>
public sealed class GameRuleTriggerSystem : EntitySystem
{
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly IAdminLogManager _adminLogger = default!;

    /// <summary>
    /// Правила, которые уже запускались триггером в этом раунде.
    /// </summary>
    private readonly HashSet<string> _triggeredRules = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AddGameRuleOnTriggerComponent, TriggerEvent>(AddRuleOnTrigger);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    /// <summary>
    /// Запускалось ли правило триггером в этом раунде.
    /// </summary>
    public bool HasTriggered(string ruleId) => _triggeredRules.Contains(ruleId);

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _triggeredRules.Clear();
    }

    private void AddRuleOnTrigger(Entity<AddGameRuleOnTriggerComponent> ent, ref TriggerEvent args)
    {
        if (args.Key != null && !ent.Comp.KeysIn.Contains(args.Key))
            return;

        // Одноразовое правило запускается триггером только один раз за раунд.
        // Случайные ивенты сюда не пишут, поэтому не мешают контракту вызвать отряд.
        if (ent.Comp.OnlyOnce && HasTriggered(ent.Comp.GameRule.Id))
        {
            args.Handled = true;
            return;
        }

        if (ent.Comp.OnlyOnce)
            _triggeredRules.Add(ent.Comp.GameRule.Id);

        var rule = _ticker.AddGameRule(ent.Comp.GameRule);

        _adminLogger.Add(LogType.EventStarted,
            $"{ToPrettyString(args.User):entity} added a game rule [{ent.Comp.GameRule}]" +
            $" via a trigger on {ToPrettyString(ent.Owner):entity}.");

        if (ent.Comp.StartRule && _ticker.RunLevel == GameRunLevel.InRound)
        {
            _ticker.StartGameRule(rule);
            _adminLogger.Add(LogType.EventStarted, $"{ToPrettyString(args.User):entity} started game rule [{ent.Comp.GameRule}].");
        }

        args.Handled = true;
    }
}
