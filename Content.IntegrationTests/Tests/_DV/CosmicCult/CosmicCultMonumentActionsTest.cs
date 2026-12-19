// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._DV.CosmicCult;
using Content.Server._DV.CosmicCult.Abilities;
using Content.Server._DV.CosmicCult.Components;
using Content.Shared._DV.CosmicCult;
using Content.Shared._DV.CosmicCult.Components;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._DV.CosmicCult;

/// <summary>
/// A cosmic cult leader loses the monument placement action when the Monument is placed and the move action
/// when it is used or the cult reaches tier 3. Deconversion later shuts down the lead component and used to log
/// "Attempted to remove an action ... from an entity that it was never attached to" for those already removed actions.
/// </summary>
[TestFixture]
[TestOf(typeof(CosmicCultSystem))]
[TestOf(typeof(CosmicMonumentSystem))]
public sealed class CosmicCultMonumentActionsTest
{
    [Test]
    public async Task DeconversionAfterMonumentActionsRemovedDoesNotLogError()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        EntityUid rule = default;
        EntityUid leader = default;
        EntityUid monument = default;

        await server.WaitPost(() =>
        {
            var entMan = server.EntMan;

            rule = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
            entMan.AddComponent<CosmicCultRuleComponent>(rule);

            leader = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.AddComponent<CosmicCultComponent>(leader);
            var leaderAssociation = entMan.AddComponent<CosmicCultAssociatedRuleComponent>(leader);
            leaderAssociation.CultGamerule = rule;
            entMan.AddComponent<CosmicCultLeadComponent>(leader);

            monument = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
            entMan.AddComponent<MonumentComponent>(monument);
            var monumentAssociation = entMan.AddComponent<CosmicCultAssociatedRuleComponent>(monument);
            monumentAssociation.CultGamerule = rule;
        });

        await server.WaitAssertion(() =>
        {
            var lead = server.EntMan.GetComponent<CosmicCultLeadComponent>(leader);
            Assert.That(lead.CosmicMonumentPlaceActionEntity, Is.Not.Null);
        });

        await server.WaitPost(() =>
        {
            var entMan = server.EntMan;
            var lead = entMan.GetComponent<CosmicCultLeadComponent>(leader);
            var actionsComp = entMan.GetComponent<ActionsComponent>(leader);

            // Placing the Monument consumes the placement action.
            var placeAction = lead.CosmicMonumentPlaceActionEntity!.Value;
            entMan.EventBus.RaiseLocalEvent(leader, new EventCosmicPlaceMonument { Performer = leader });

            Assert.That(entMan.GetComponent<ActionComponent>(placeAction).AttachedEntity, Is.Null);
            Assert.That(actionsComp.Actions, Does.Not.Contain(placeAction));

            // Tier 1 grants the move action.
            var monumentSystem = server.System<MonumentSystem>();
            var monumentComp = entMan.GetComponent<MonumentComponent>(monument);
            monumentSystem.MonumentTier1((monument, monumentComp));

            var moveAction = lead.CosmicMonumentMoveActionEntity;
            Assert.That(moveAction, Is.Not.Null);
            Assert.That(entMan.GetComponent<ActionComponent>(moveAction!.Value).AttachedEntity, Is.EqualTo(leader));

            // Use the move action, then reach tier 3. Tier 3 used to try removing the already used action by performer.
            server.System<SharedActionsSystem>().RemoveAction(leader, moveAction.Value);
            Assert.That(entMan.GetComponent<ActionComponent>(moveAction.Value).AttachedEntity, Is.Null);

            monumentSystem.MonumentTier3((monument, monumentComp));
        });

        await server.WaitPost(() =>
        {
            // Deconversion removes the cult component, which removes the lead component.
            server.EntMan.RemoveComponent<CosmicCultComponent>(leader);
        });

        await server.WaitRunTicks(2);
        await pair.CleanReturnAsync();
    }
}
