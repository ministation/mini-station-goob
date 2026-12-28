// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Content.Server._Mini.NtVault;
using Content.Server._NF.StationEvents.Components;
using Content.Shared.GameTicking;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class NtVaultRoundEndTest
{
    [Test]
    public async Task RoundEndEvaluatesActiveVault()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        EntityUid ruleEntity = default;
        NtVaultProtectionComponent vault = default!;

        await server.WaitPost(() =>
        {
            var grid = maps.CreateGridEntity(map.MapId);
            maps.SetTile(grid, Vector2i.Zero, map.Tile.Tile);

            vault = entMan.EnsureComponent<NtVaultProtectionComponent>(grid.Owner);
            vault.Reward = 0; // No payroll database calls in this wiring test.

            ruleEntity = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            var rule = entMan.EnsureComponent<BluespaceErrorRuleComponent>(ruleEntity);
            // GridsUid is written only by BluespaceErrorRule; populate it via reflection like other rule tests.
            var grids = (List<EntityUid>) typeof(BluespaceErrorRuleComponent)
                .GetField("GridsUid", BindingFlags.Instance | BindingFlags.Public)!
                .GetValue(rule)!;
            grids.Add(grid.Owner);
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(vault.SnapshotTaken, Is.True, "the active vault must be snapshotted before round end");
            Assert.That(vault.Evaluated, Is.False, "the vault must not be evaluated while the event is running");

            entMan.EventBus.RaiseLocalEvent(ruleEntity, new RoundEndedEvent(1, TimeSpan.Zero), broadcast: true);

            Assert.That(vault.Evaluated, Is.True,
                "a vault event still active at round end must be evaluated before payroll cleanup");
            entMan.DeleteEntity(ruleEntity);
        });

        // Production raises this in ResettingCleanup after EndRound; without it round-scoped state
        // leaks into the next test on the pooled pair, e.g. ShipyardSystem._ended.
        await server.WaitPost(() =>
            entMan.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent()));

        await pair.CleanReturnAsync();
    }
}
