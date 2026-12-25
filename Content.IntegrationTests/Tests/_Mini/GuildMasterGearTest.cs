// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.TypanWar;
using Content.Server.Destructible;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.Station.Systems;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.Destructible.Thresholds.Triggers;
using Content.Shared.Mindshield.Components;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Turrets;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class GuildMasterGearTest
{
    [Test]
    public async Task GuildMasterKitFitsCentcommBackpack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var protoMan = server.ProtoMan;
            var storage = server.System<SharedStorageSystem>();
            var gear = protoMan.Index<StartingGearPrototype>("AdventurerGuildMasterGear");
            Assert.That(gear.Equipment.TryGetValue("back", out var backpack), Is.True,
                "Guild master gear must equip a backpack directly");
            Assert.That(backpack.Id, Is.EqualTo("ClothingBackpackCentcomm"),
                "Guild master must always wear the Centcomm backpack");

            var loadout = protoMan.Index<RoleLoadoutPrototype>("JobAdventurerGuildMaster");
            Assert.That(loadout.Groups.ConvertAll(group => group.Id), Does.Not.Contain("CommonBackpack"),
                "Guild master loadout must not allow swapping the Centcomm backpack");

            Assert.That(gear.Storage.TryGetValue("back", out var items), Is.True, "Guild master gear must fill the backpack");
            Assert.That(items, Is.Not.Empty);
            Assert.That(items!.ConvertAll(item => item.Id), Does.Not.Contain("ClothingMaskGas"),
                "Guild master must not spawn with a gas mask in the backpack");

            var failures = new List<string>();
            var bag = entMan.SpawnEntity(backpack, map.GridCoords);
            foreach (var item in items!)
            {
                var spawned = entMan.SpawnEntity(item, map.GridCoords);
                if (!storage.Insert(bag, spawned, out _, out var reason, playSound: false))
                    failures.Add($"{backpack} cannot fit {item}: {reason}");
            }

            Assert.That(failures, Is.Empty, string.Join("; ", failures));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GuildMasterSpawnsWithMindShieldAndBridgeExemptions()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid master = default;
        EntityUid turret = default;
        EntityUid intruder = default;
        EntityUid airlock = default;

        await server.WaitPost(() =>
        {
            var spawning = server.System<StationSpawningSystem>();
            var mapSystem = server.System<SharedMapSystem>();
            var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
            var grid = map.Grid.Owner;
            for (var x = 0; x <= 6; x++)
            {
                for (var y = 0; y <= 3; y++)
                    mapSystem.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            var profile = HumanoidCharacterProfile.Random();
            master = spawning.SpawnPlayerMob(new EntityCoordinates(grid, new Vector2(1.5f, 2.5f)),
                "AdventurerGuildMaster", profile, station: null);
            // Player presence keeps proximity NPC sleep systems from disabling the bridge turret HTN.
            server.PlayerMan.SetAttachedEntity(pair.Player!, master, true);
            turret = entMan.SpawnEntity("WeaponEnergyTurretGuildMaster",
                new EntityCoordinates(grid, new Vector2(1.5f, 1.5f)));
            intruder = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, new Vector2(2.5f, 1.5f)));
            airlock = entMan.SpawnEntity("AirlockCentralCommandBridgeGlassLocked",
                new EntityCoordinates(grid, new Vector2(5.5f, 1.5f)));
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<MindShieldComponent>(master), Is.True,
                "guild master must spawn with a mindshield implant");
            Assert.That(entMan.HasComponent<GuildMallManagerComponent>(master), Is.True,
                "guild master must get the mall manager component");

            var accessTags = server.System<AccessReaderSystem>().FindAccessTags(master);
            Assert.That(accessTags, Does.Contain(new ProtoId<AccessLevelPrototype>("CentralCommand")),
                "guild master must have CentralCommand access for the bridge doors");
            Assert.That(accessTags, Does.Contain(new ProtoId<AccessLevelPrototype>("Command")));

            var targeting = server.System<TurretTargetSettingsSystem>();
            var turretSettings = entMan.GetComponent<TurretTargetSettingsComponent>(turret);
            var turretEnt = new Entity<TurretTargetSettingsComponent>(turret, turretSettings);
            Assert.That(targeting.EntityIsTargetForTurret(turretEnt, master), Is.False,
                "bridge turret must not target the guild master");
            Assert.That(targeting.EntityIsTargetForTurret(turretEnt, intruder), Is.True,
                "bridge turret must still target unauthorized intruders");
            Assert.That(entMan.GetComponent<DeployableTurretComponent>(turret).Enabled, Is.True,
                "bridge turret must start active");
            Assert.That(entMan.GetComponent<HTNComponent>(turret).Enabled, Is.True);

            Assert.That(entMan.GetComponent<TagComponent>(airlock).Tags,
                Does.Contain(new ProtoId<TagPrototype>("EmagImmune")),
                "bridge door must be emag immune");
            Assert.That(entMan.GetComponent<WiresPanelSecurityComponent>(airlock).WiresAccessible, Is.False,
                "bridge door wires must not be accessible");

            var destructible = entMan.GetComponent<DestructibleComponent>(airlock);
            Assert.That(destructible.Thresholds, Is.Not.Empty);
            foreach (var threshold in destructible.Thresholds)
            {
                var trigger = threshold.Trigger as DamageTrigger;
                Assert.That(trigger, Is.Not.Null);
                Assert.That(trigger!.Damage.Float(), Is.GreaterThan(100000f),
                    "bridge door must withstand ordinary damage");
            }
        });

        // Let the active bridge turret plan, aim and engage the intruder. HTN planning runs off the
        // tick thread, so yield briefly between tick batches instead of running one huge batch.
        for (var i = 0; i < 12; i++)
        {
            await pair.RunTicksSync(20);
            await Task.Delay(25);
        }

        await server.WaitAssertion(() =>
        {
            var masterStamina = entMan.GetComponent<StaminaComponent>(master);
            var intruderStamina = entMan.GetComponent<StaminaComponent>(intruder);
            var deployable = entMan.GetComponent<DeployableTurretComponent>(turret);
            var htn = entMan.GetComponent<HTNComponent>(turret);
            Assert.That(masterStamina.StaminaDamage, Is.EqualTo(0f),
                "bridge turret must not attack the guild master");

            var combatInfo = entMan.TryGetComponent<NPCRangedCombatComponent>(turret, out var combat)
                ? $"target={combat.Target}, status={combat.Status}, inLos={combat.TargetInLOS}, shoot={combat.ShootAccumulator:0.00}"
                : "no ranged combat component";
            combatInfo += $"; deployable={deployable.Enabled}/{deployable.CurrentState}, htn={htn.Enabled}, plan={htn.Plan != null}, activeNpc={entMan.HasComponent<Content.Shared.NPC.ActiveNPCComponent>(turret)}";
            Assert.That(intruderStamina.StaminaDamage, Is.GreaterThan(0f),
                $"bridge turret must attack unauthorized intruders ({combatInfo})");
        });

        await pair.CleanReturnAsync();
    }
}
