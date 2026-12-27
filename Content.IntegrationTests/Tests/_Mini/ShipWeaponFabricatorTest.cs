// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Power.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Content.Shared.Shuttles.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Ship weapon blueprint boards feed the fabricator, produce flatpacks and are gated by RnD nodes.
/// </summary>
[TestFixture]
public sealed class ShipWeaponFabricatorTest
{
    private static readonly (string Board, string Flatpack, string Turret)[] Blueprints =
    {
        ("MiniShuttleMachineGunCircuitboard", "MiniShuttleMachineGunFlatpack", "MiniShuttleMachineGun"),
        ("MiniShuttleLaserCircuitboard", "MiniShuttleLaserFlatpack", "MiniShuttleLaser"),
        ("MiniShuttleIonCircuitboard", "MiniShuttleIonFlatpack", "MiniShuttleIon"),
        ("MiniShuttleGrenadeCircuitboard", "MiniShuttleGrenadeFlatpack", "MiniShuttleGrenade"),
        ("MiniShuttleAutocannonCircuitboard", "MiniShuttleAutocannonFlatpack", "MiniShuttleAutocannon"),
        ("MiniShuttleRailgunCircuitboard", "MiniShuttleRailgunFlatpack", "MiniShuttleRailgun"),
        ("MiniShuttlePlasmaCircuitboard", "MiniShuttlePlasmaFlatpack", "MiniShuttlePlasma"),
        ("MiniShuttleRocketCircuitboard", "MiniShuttleRocketFlatpack", "MiniShuttleRocket"),
    };

    [Test]
    public async Task BlueprintsFeedFabricatorAndResearchUnlocksThem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var compFact = server.ResolveDependency<IComponentFactory>();
        var materialStorage = server.System<SharedMaterialStorageSystem>();

        // Blueprints are fabricator items, not machine boards, and every one points at an existing flatpack.
        foreach (var (boardId, flatpackId, turretId) in Blueprints)
        {
            var boardProto = protoMan.Index<EntityPrototype>(boardId);
            Assert.Multiple(() =>
            {
                Assert.That(boardProto.TryGetComponent<MachineBoardComponent>(out _, compFact), Is.False,
                    $"{boardId} must not be a machine board");
                Assert.That(boardProto.TryGetComponent<ShipWeaponBlueprintComponent>(out var blueprint, compFact), Is.True,
                    $"{boardId} must be a fabricator blueprint");
                Assert.That(blueprint!.Flatpack.Id, Is.EqualTo(flatpackId), $"{boardId} flatpack");
                Assert.That(blueprint.FabricationTime, Is.GreaterThan(0f), $"{boardId} fabrication time");
                Assert.That(blueprint.Materials, Is.Not.Empty, $"{boardId} materials");
            });

            var flatpack = protoMan.Index<EntityPrototype>(flatpackId);
            Assert.Multiple(() =>
            {
                Assert.That(flatpack.TryGetComponent<FlatpackComponent>(out var flatpackComp, compFact), Is.True,
                    $"{flatpackId} must have a Flatpack component");
                Assert.That(flatpackComp!.Entity, Is.EqualTo(new EntProtoId(turretId)),
                    $"{flatpackId} must unpack into {turretId}");
            });
        }

        // Old nodes no longer hand out turret blueprints.
        var construction = protoMan.Index<TechnologyPrototype>("Construction").RecipeUnlocks.Select(r => r.Id).ToList();
        var shuttleEngineering = protoMan.Index<TechnologyPrototype>("ShuttleEngineering").RecipeUnlocks.Select(r => r.Id).ToList();
        foreach (var (boardId, _, _) in Blueprints)
        {
            Assert.That(construction, Does.Not.Contain(boardId), $"Construction must not unlock {boardId}");
            Assert.That(shuttleEngineering, Does.Not.Contain(boardId), $"ShuttleEngineering must not unlock {boardId}");
        }

        // New nodes exist and unlock the expected recipes.
        var expectedNodes = new (string Node, string[] Recipes)[]
        {
            ("ShuttleWeaponFabrication", new[] { "MiniShuttleWeaponFabricatorCircuitboard", "MiniShuttleMachineGunCircuitboard", "MiniShuttleAutocannonCircuitboard" }),
            ("ShuttleEnergyArmament", new[] { "MiniShuttleLaserCircuitboard", "MiniShuttleIonCircuitboard", "MiniShuttleGrenadeCircuitboard" }),
            ("ShuttleHeavyArmament", new[] { "MiniShuttleRailgunCircuitboard", "MiniShuttlePlasmaCircuitboard", "MiniShuttleRocketCircuitboard" }),
            ("ShuttleAmmunitionStorage", new[] { "MiniShuttleAmmoSiloCircuitboard" }),
        };
        foreach (var (nodeId, recipes) in expectedNodes)
        {
            var tech = protoMan.Index<TechnologyPrototype>(nodeId);
            var unlocks = tech.RecipeUnlocks.Select(r => r.Id).ToList();
            Assert.That(tech.Discipline.Id, Is.EqualTo("Engineering"), $"{nodeId} discipline");
            foreach (var recipe in recipes)
                Assert.That(unlocks, Does.Contain(recipe), $"{nodeId} must unlock {recipe}");
        }

        Assert.That(protoMan.HasIndex<LatheRecipePrototype>("MiniShuttleWeaponFabricatorCircuitboard"), Is.True);
        Assert.That(protoMan.HasIndex<LatheRecipePrototype>("MiniShuttleAmmoSiloCircuitboard"), Is.True);
        Assert.That(protoMan.Index<TechnologyPrototype>("TypanBasicShuttleArmament").RecipeUnlocks.Select(r => r.Id),
            Does.Contain("MiniShuttleWeaponFabricatorCircuitboard"), "Typan must still get the fabricator board");

        var map = await pair.CreateTestMap();
        EntityUid fabricator = default;
        EntityUid actor = default;
        await server.WaitPost(() =>
        {
            fabricator = entMan.SpawnEntity("MiniShuttleWeaponFabricator", map.GridCoords);
            actor = entMan.SpawnEntity("MobHuman", map.GridCoords);
        });
        await server.WaitRunTicks(2);

        EntityUid board = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ApcPowerReceiverComponent>(fabricator, out var power), Is.True);
            power!.NeedsPower = false;
            power.Powered = true;

            Assert.That(materialStorage.TryChangeMaterialAmount(fabricator, "Steel", 500), Is.True);
            Assert.That(materialStorage.TryChangeMaterialAmount(fabricator, "Plastic", 200), Is.True);

            board = entMan.SpawnEntity("MiniShuttleMachineGunCircuitboard", map.GridCoords);
            var coords = entMan.GetComponent<TransformComponent>(fabricator).Coordinates;
            entMan.EventBus.RaiseLocalEvent(fabricator, new InteractUsingEvent(actor, board, fabricator, coords), true);

            var comp = entMan.GetComponent<ShipWeaponFabricatorComponent>(fabricator);
            Assert.That(comp.BoardContainer.ContainedEntities, Does.Contain(board), "blueprint must be inserted");
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ShipWeaponFabricatorComponent>(fabricator);
            Assert.That(comp.Fabricating, Is.True, "fabrication must start automatically");
            Assert.That(materialStorage.GetMaterialAmount(fabricator, "Steel"), Is.EqualTo(500),
                "materials must not be consumed before completion");
            Assert.That(materialStorage.GetMaterialAmount(fabricator, "Plastic"), Is.EqualTo(200),
                "materials must not be consumed before completion");
        });

        // Machine gun blueprint takes 8 seconds, run well past that.
        await server.WaitRunTicks(300);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ShipWeaponFabricatorComponent>(fabricator);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Fabricating, Is.False, "fabrication must finish");
                Assert.That(comp.BoardContainer.ContainedEntities, Is.Empty, "blueprint must be consumed");
                Assert.That(entMan.Deleted(board) || entMan.IsQueuedForDeletion(board), Is.True,
                    "consumed blueprint must be deleted");
                Assert.That(materialStorage.GetMaterialAmount(fabricator, "Steel"), Is.EqualTo(0),
                    "steel must be consumed");
                Assert.That(materialStorage.GetMaterialAmount(fabricator, "Plastic"), Is.EqualTo(0),
                    "plastic must be consumed");
            });

            var flatpack = EntityUid.Invalid;
            var query = entMan.EntityQueryEnumerator<FlatpackComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                if (entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "MiniShuttleMachineGunFlatpack")
                {
                    flatpack = uid;
                    break;
                }
            }

            Assert.That(flatpack, Is.Not.EqualTo(EntityUid.Invalid), "fabricator must spawn the flatpack");
        });

        // Cutting power during fabrication cancels it without consuming the blueprint or materials.
        await server.WaitAssertion(() =>
        {
            Assert.That(materialStorage.TryChangeMaterialAmount(fabricator, "Steel", 500), Is.True);
            Assert.That(materialStorage.TryChangeMaterialAmount(fabricator, "Glass", 500), Is.True);
            Assert.That(materialStorage.TryChangeMaterialAmount(fabricator, "Plastic", 300), Is.True);

            board = entMan.SpawnEntity("MiniShuttleLaserCircuitboard", map.GridCoords);
            var coords = entMan.GetComponent<TransformComponent>(fabricator).Coordinates;
            entMan.EventBus.RaiseLocalEvent(fabricator, new InteractUsingEvent(actor, board, fabricator, coords), true);
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ShipWeaponFabricatorComponent>(fabricator);
            Assert.That(comp.Fabricating, Is.True, "laser blueprint must start fabricating");
            var power = entMan.GetComponent<ApcPowerReceiverComponent>(fabricator);
            power.NeedsPower = true;
            power.Powered = false;
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ShipWeaponFabricatorComponent>(fabricator);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Fabricating, Is.False, "power loss must cancel fabrication");
                Assert.That(comp.BoardContainer.ContainedEntities, Does.Contain(board),
                    "blueprint must remain after cancellation");
                Assert.That(materialStorage.GetMaterialAmount(fabricator, "Steel"), Is.EqualTo(500),
                    "cancelled fabrication must not consume steel");
                Assert.That(materialStorage.GetMaterialAmount(fabricator, "Glass"), Is.EqualTo(500),
                    "cancelled fabrication must not consume glass");
                Assert.That(materialStorage.GetMaterialAmount(fabricator, "Plastic"), Is.EqualTo(300),
                    "cancelled fabrication must not consume plastic");
            });
        });

        await pair.CleanReturnAsync();
    }
}
