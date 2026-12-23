// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Goobstation.Server.StationEvents.Components;
using Content.Goobstation.Server.StationEvents.SecretPlus;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
[Category("GameRuleTests")]
public sealed class SectorFreightTest
{
    /// <summary>
    ///     SectorFreight is scheduled by SecretPlus, which requires every fireable event to have
    ///     a non-null chaos score. Without one the scheduler logs "Tried running event SectorFreight,
    ///     but chaos score was null" and skips the event.
    /// </summary>
    [Test]
    public async Task SectorFreightHasChaosScoreForSecretPlus()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var prototypeManager = server.ResolveDependency<IPrototypeManager>();
        var componentFactory = server.ResolveDependency<IComponentFactory>();
        var entityTable = server.System<EntityTableSystem>();
        var secretPlus = server.System<SecretPlusSystem>();

        await server.WaitAssertion(() =>
        {
            var fireableEvents = new HashSet<string>();
            foreach (var preset in prototypeManager.EnumeratePrototypes<EntityPrototype>())
            {
                if (!preset.TryGetComponent<SelectedGameRulesComponent>(out var selectedRules, componentFactory))
                    continue;

                foreach (var eventId in entityTable.GetSpawns(selectedRules.ScheduledGameRules))
                    fireableEvents.Add(eventId.Id);
            }

            Assert.That(fireableEvents, Does.Contain("SectorFreight"),
                "SectorFreight must be scheduled by a SecretPlus event table");

            var prototype = prototypeManager.Index<EntityPrototype>("SectorFreight");
            Assert.That(prototype.TryGetComponent<GameRuleComponent>(out var gameRule, componentFactory), Is.True,
                "SectorFreight must have a GameRuleComponent");
            Assert.That(secretPlus.GetChaosScore(prototype, gameRule), Is.Not.Null,
                "SectorFreight must define a chaos score so SecretPlus can schedule it");
        });

        await pair.CleanReturnAsync();
    }
}
