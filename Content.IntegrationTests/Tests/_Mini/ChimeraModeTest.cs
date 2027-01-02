// SPDX-License-Identifier: MIT

#nullable enable
using System.Linq;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.Mind;
using Content.Server.Nuke;
using Content.Server.Roles;
using Content.Shared.Clothing.Components;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.NukeOps;
using Content.Shared.Roles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
[Category("GameRuleTests")]
public sealed class ChimeraModeTest
{
    [Test]
    public async Task ChimeraPresetStartsWithOutpostShuttleAndSquad()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            Connected = true,
            InLobby = true
        });

        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<Robust.Server.GameObjects.MapSystem>();
        var ticker = server.System<GameTicker>();
        var mindSys = server.System<MindSystem>();
        var roleSys = server.System<RoleSystem>();
        var invSys = server.System<InventorySystem>();
        var factionSys = server.System<NpcFactionSystem>();

        var dummies = await server.AddDummySessions(2);
        await pair.RunTicksSync(5);
        await pair.SetAntagPreference("ChimeraVocalist", true);
        await pair.SetAntagPreference("ChimeraChemist", true, dummies[0].UserId);

        ticker.ToggleReadyAll(true);
        await pair.WaitCommand("forcepreset Chimera");
        await pair.RunTicksSync(15);

        await server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(entMan.Count<NukeopsRuleComponent>(), Is.EqualTo(1));
            var rule = entMan.AllComponents<NukeopsRuleComponent>().Single();
            Assert.That(entMan.GetComponent<MetaDataComponent>(rule.Uid).EntityPrototype?.ID, Is.EqualTo("Chimera"));

            var gridsRule = entMan.GetComponent<RuleGridsComponent>(rule.Uid);
            Assert.That(gridsRule.Map, Is.Not.Null);
            Assert.That(mapSys.MapExists(gridsRule.Map.Value), Is.True);
            var nukieMap = mapSys.GetMap(gridsRule.Map.Value);
            Assert.That(mapSys.IsInitialized(nukieMap), Is.True);
            Assert.That(mapSys.IsPaused(nukieMap), Is.False);
            Assert.That(gridsRule.MapGrids, Is.Not.Empty);

            var shuttles = entMan.AllComponents<NukeOpsShuttleComponent>().Where(x => x.Component.AssociatedRule == rule.Uid).ToList();
            Assert.That(shuttles, Has.Count.EqualTo(1));
            Assert.That(entMan.Count<NukeComponent>(), Is.GreaterThanOrEqualTo(1));

            var player = pair.Player!.AttachedEntity!.Value;
            var second = dummies[0].AttachedEntity!.Value;
            foreach (var mob in new[] { player, second })
            {
                Assert.That(entMan.EntityExists(mob), Is.True);
                Assert.That(entMan.HasComponent<NukeOperativeComponent>(mob), Is.True);
                Assert.That(entMan.GetComponent<TransformComponent>(mob).MapUid, Is.EqualTo((EntityUid?)nukieMap));
                Assert.That(factionSys.IsMember(mob, new ProtoId<NpcFactionPrototype>("Syndicate")), Is.True);
                var mind = mindSys.GetMind(mob)!.Value;
                Assert.That(roleSys.MindIsAntagonist(mind), Is.True);
                Assert.That(roleSys.MindHasRole<NukeopsRoleComponent>(mind), Is.True);

                var filledSlots = 0;
                var en = invSys.GetSlotEnumerator(mob);
                while (en.NextItem(out _)) filledSlots++;
                Assert.That(filledSlots, Is.GreaterThanOrEqualTo(8));
            }

            Assert.That(invSys.TryGetSlotEntity(player, "outerClothing", out var outerUid), Is.True);
            Assert.That(entMan.TryGetComponent<ToggleableClothingComponent>(outerUid, out var suitToggle), Is.True);
            Assert.That(suitToggle!.ClothingPrototypes.Count, Is.GreaterThanOrEqualTo(1));
        });

        ticker.SetGamePreset((GamePresetPrototype?)null);
        await pair.CleanReturnAsync();
    }
}
