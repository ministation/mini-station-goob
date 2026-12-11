// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable annotations

using System;
using System.Linq;
using Content.Goobstation.Server.Achievements;
using Content.Goobstation.Server.Achievements.Conditions;
using Content.Server._Mini.JobListings;
using Content.Shared._Mini.JobListings;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Goobstation.Achievements;

/// <summary>
/// Guards the PathToLegend achievement: it must listen for the final job runner contract,
/// and that contract must be able to push the job board to its highest reputation level.
/// </summary>
[TestFixture]
public sealed class FinalContractAchievementTest
{
    private const string AchievementId = "PathToLegend";
    private const string ContractId = "CallInSyndicateSideJob";
    private const string JobBoardId = "JobRunnerJobBoard";

    [Test]
    public async Task PathToLegendIsWiredToTheFinalContract()
    {
        await using var pair = await PoolManager.GetServerClient();

        var server = pair.Server;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var compFactory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            Assert.That(protoMan.HasIndex<AchievementPrototype>(AchievementId), Is.True,
                AchievementId + " achievement prototype is missing");

            var achievement = protoMan.Index<AchievementPrototype>(AchievementId);
            Assert.That(achievement.Category.Id, Is.EqualTo("Antagonist"),
                AchievementId + " must stay in the Antagonist category");
            Assert.That(achievement.Condition, Is.InstanceOf<FinalContractCompletedCondition>(),
                AchievementId + " must use FinalContractCompletedCondition");

            var condition = (FinalContractCompletedCondition) achievement.Condition;
            Assert.That(condition.Contracts.Select(p => p.Id), Does.Contain(ContractId),
                AchievementId + " does not listen for " + ContractId);

            Assert.That(protoMan.TryIndex<EntityPrototype>(ContractId, out var contractProto), Is.True,
                ContractId + " prototype is missing");
            Assert.That(contractProto!.TryComp<SideJobComponent>(out var sideJob, compFactory), Is.True,
                ContractId + " has no SideJob component");
            Assert.That(contractProto.TryComp<LevelRestrictedSideJobComponent>(out var restriction, compFactory), Is.True,
                ContractId + " has no level restriction");

            Assert.That(protoMan.TryIndex<EntityPrototype>(JobBoardId, out var boardProto), Is.True,
                JobBoardId + " prototype is missing");
            Assert.That(boardProto!.TryComp<JobListingsComponent>(out var listings, compFactory), Is.True,
                JobBoardId + " has no JobListings component");

            var levels = listings!.ReputationLevels;
            Assert.That(levels.Count, Is.GreaterThan(0), JobBoardId + " has no reputation levels");

            // The contract is only offered from a certain level, so that is the lowest
            // reputation it can be claimed at. Claiming it must reach the top level.
            var minimumLevel = Math.Clamp(restriction!.Level, 1, levels.Count);
            var reputationBeforeClaim = levels[minimumLevel - 1];
            Assert.That(reputationBeforeClaim + sideJob!.ReputationGain, Is.GreaterThanOrEqualTo(levels[levels.Count - 1]),
                "the final contract must be able to reach the top reputation level of the job board");
        });

        await pair.CleanReturnAsync();
    }
}
