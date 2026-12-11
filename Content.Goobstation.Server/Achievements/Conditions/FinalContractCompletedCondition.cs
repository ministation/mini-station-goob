// SPDX-FileCopyrightText: 2026 Goob Station Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini.JobListings;
using Content.Shared.Mind;
using Robust.Server.Player;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server.Achievements.Conditions;

/// <summary>
/// Срабатывает, когда игрок завершает финальный контракт набора и достигает
/// максимальной репутации этого набора.
/// </summary>
public sealed partial class FinalContractCompletedCondition : AchievementCondition
{
    /// <summary>
    /// Первое условие: прототипы контрактов, завершение которых засчитывается.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> Contracts = new();

    /// <summary>
    /// Второе условие: минимальная репутация, которая должна быть достигнута
    /// после завершения контракта.
    /// </summary>
    [DataField]
    public int MinimumReputation = 10000;
}

public sealed partial class FinalContractCompletedConditionSystem : AchievementConditionSystem<FinalContractCompletedCondition>
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private EntityQuery<MindComponent> _mindQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<JobListingsComponent, SideJobCompletedEvent>(OnCompleted);
    }

    private void OnCompleted(Entity<JobListingsComponent> ent, ref SideJobCompletedEvent args)
    {
        if (Entries.Count == 0 || !_mindQuery.TryComp(args.Mind, out var mind))
            return;

        foreach (var (proto, condition) in Entries)
        {
            // Первое условие — завершён именно финальный контракт набора.
            if (!condition.Contracts.Contains(args.SideJobPrototype))
                continue;

            // Второе условие — достигнута максимальная репутация набора.
            if (args.Reputation < condition.MinimumReputation)
                continue;

            // Предпочитаем сущность игрока: так проверяются Requirements достижения.
            // Если сущности нет (например, игрок в госте), начисляем по сессии.
            if (mind.OwnedEntity is { } player && Achievements.CanProgress(player, out _))
                Achievements.AddProgress(player, proto);
            else if (_player.TryGetSessionById(mind.UserId, out var session))
                Achievements.AddProgress(session, proto);
        }
    }
}
