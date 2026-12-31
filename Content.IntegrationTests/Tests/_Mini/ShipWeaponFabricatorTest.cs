// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Power.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Power;
using Content.Shared.Research.Prototypes;
using Content.Shared.Shuttles.Components;
using Content.Shared.UserInterface;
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

    private static readonly (string Board, string Output, int AmmoCount)[] AmmoBlueprints =
    {
        ("MiniShuttleMachineGunAmmoCircuitboard", "MiniShuttleMachineGunAmmo", 500),
        ("MiniShuttleLaserAmmoCircuitboard", "MiniShuttleLaserAmmo", 45),
        ("MiniShuttleIonAmmoCircuitboard", "MiniShuttleIonAmmo", 4),
        ("MiniShuttleAutocannonAmmoCircuitboard", "MiniShuttleAutocannonAmmo", 100),
        ("MiniShuttleRailgunAmmoCircuitboard", "MiniShuttleRailgunAmmo", 25),
        ("MiniShuttleRocketAmmoCircuitboard", "MiniShuttleRocketAmmo", 10),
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
        var hands = server.System<SharedHandsSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();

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

        // Ammo blueprints produce ammo items directly; their counts match the configured boxes.
        foreach (var (boardId, outputId, ammoCount) in AmmoBlueprints)
        {
            var boardProto = protoMan.Index<EntityPrototype>(boardId);
            Assert.Multiple(() =>
            {
                Assert.That(boardProto.TryGetComponent<MachineBoardComponent>(out _, compFact), Is.False,
                    $"{boardId} must not be a machine board");
                Assert.That(boardProto.TryGetComponent<ShipWeaponBlueprintComponent>(out var blueprint, compFact), Is.True,
                    $"{boardId} must be a fabricator blueprint");
                Assert.That(blueprint!.Flatpack.Id, Is.EqualTo(outputId), $"{boardId} output");
                Assert.That(blueprint.FabricationTime, Is.GreaterThan(0f), $"{boardId} fabrication time");
                Assert.That(blueprint.Materials, Is.Not.Empty, $"{boardId} materials");
            });

            var outputProto = protoMan.Index<EntityPrototype>(outputId);
            Assert.Multiple(() =>
            {
                Assert.That(outputProto.TryGetComponent<ShuttleTurretAmmoComponent>(out var ammo, compFact), Is.True,
                    $"{outputId} must be a shuttle ammo item");
                Assert.That(ammo!.AmmoCount, Is.EqualTo(ammoCount), $"{outputId} ammo count");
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
            ("ShuttleWeaponFabrication", new[] { "MiniShuttleWeaponFabricatorCircuitboard", "MiniShuttleMachineGunCircuitboard", "MiniShuttleAutocannonCircuitboard", "MiniShuttleMachineGunAmmoCircuitboard", "MiniShuttleAutocannonAmmoCircuitboard" }),
            ("ShuttleEnergyArmament", new[] { "MiniShuttleLaserCircuitboard", "MiniShuttleIonCircuitboard", "MiniShuttleGrenadeCircuitboard", "MiniShuttleLaserAmmoCircuitboard", "MiniShuttleIonAmmoCircuitboard" }),
            ("ShuttleHeavyArmament", new[] { "MiniShuttleRailgunCircuitboard", "MiniShuttlePlasmaCircuitboard", "MiniShuttleRocketCircuitboard", "MiniShuttleRailgunAmmoCircuitboard", "MiniShuttleRocketAmmoCircuitboard" }),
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
        foreach (var (boardId, _, _) in AmmoBlueprints)
            Assert.That(protoMan.HasIndex<LatheRecipePrototype>(boardId), Is.True, $"{boardId} lathe recipe");

        var typanUnlocks = protoMan.Index<TechnologyPrototype>("TypanBasicShuttleArmament").RecipeUnlocks.Select(r => r.Id).ToList();
        Assert.That(typanUnlocks, Does.Contain("MiniShuttleWeaponFabricatorCircuitboard"),
            "Typan must still get the fabricator board");
        foreach (var (boardId, _, _) in AmmoBlueprints)
            Assert.That(typanUnlocks, Does.Contain(boardId), $"Typan must unlock {boardId}");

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
            Assert.That(comp.FabricationDuration, Is.EqualTo(entMan.GetComponent<ShipWeaponBlueprintComponent>(board).FabricationTime));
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
                Assert.That(comp.FabricationDuration, Is.Zero);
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

        // Activating the powered machine opens its UI through ActivatableUI; its eject message returns an installed board to the actor.
        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(fabricator, new ActivateInWorldEvent(actor, fabricator, true), true);
            Assert.That(ui.IsUiOpen(fabricator, ShipWeaponFabricatorUiKey.Key, actor), Is.True,
                "activating the powered fabricator must open its UI");
        });

        EntityUid uiBoard = default;
        await server.WaitAssertion(() =>
        {
            uiBoard = entMan.SpawnEntity("MiniShuttleMachineGunCircuitboard", map.GridCoords);
            var coords = entMan.GetComponent<TransformComponent>(fabricator).Coordinates;
            entMan.EventBus.RaiseLocalEvent(fabricator, new InteractUsingEvent(actor, uiBoard, fabricator, coords), true);
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ShipWeaponFabricatorComponent>(fabricator);
            Assert.Multiple(() =>
            {
                Assert.That(comp.BoardContainer.ContainedEntities, Does.Contain(uiBoard),
                    "board must be inserted before ejecting through the UI");
                Assert.That(comp.Fabricating, Is.False, "board without stored materials must stay idle");
            });

            Assert.That(ui.TryGetUiState<ShipWeaponFabricatorBuiState>(fabricator, ShipWeaponFabricatorUiKey.Key, out var state),
                Is.True, "fabricator must push UI state when a board is inserted");
            Assert.That(state!.Blueprint, Is.EqualTo(new EntProtoId("MiniShuttleMachineGunCircuitboard")),
                "UI state must identify the inserted blueprint");

            entMan.EventBus.RaiseLocalEvent(fabricator, new ShipWeaponFabricatorEjectMessage { Actor = actor }, true);

            Assert.Multiple(() =>
            {
                Assert.That(comp.BoardContainer.ContainedEntities, Does.Not.Contain(uiBoard),
                    "eject message must remove the board from the fabricator");
                Assert.That(hands.IsHolding(actor, uiBoard), Is.True,
                    "eject message must place the board in the actor's hand");
            });

            Assert.That(ui.TryGetUiState<ShipWeaponFabricatorBuiState>(fabricator, ShipWeaponFabricatorUiKey.Key, out var ejectedState),
                Is.True, "fabricator must push UI state after ejecting");
            Assert.That(ejectedState!.Blueprint, Is.Null, "UI state must clear the blueprint after ejecting");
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

            entMan.EventBus.RaiseLocalEvent(fabricator, new ShipWeaponFabricatorEjectMessage { Actor = actor }, true);
            Assert.Multiple(() =>
            {
                Assert.That(comp.BoardContainer.ContainedEntities, Does.Contain(board),
                    "eject message must be refused while fabricating");
                Assert.That(hands.IsHolding(actor, board), Is.False,
                    "fabricating board must not be placed in the actor's hand");
            });

            var power = entMan.GetComponent<ApcPowerReceiverComponent>(fabricator);
            power.NeedsPower = true;
            power.Powered = false;
            var powerChanged = new PowerChangedEvent(false, 0f);
            entMan.EventBus.RaiseLocalEvent(fabricator, ref powerChanged, true);
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ShipWeaponFabricatorComponent>(fabricator);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Fabricating, Is.False, "power loss must cancel fabrication");
                Assert.That(comp.FabricationDuration, Is.Zero);
                Assert.That(comp.BoardContainer.ContainedEntities, Does.Contain(board),
                    "blueprint must remain after cancellation");
                Assert.That(materialStorage.GetMaterialAmount(fabricator, "Steel"), Is.EqualTo(500),
                    "cancelled fabrication must not consume steel");
                Assert.That(materialStorage.GetMaterialAmount(fabricator, "Glass"), Is.EqualTo(500),
                    "cancelled fabrication must not consume glass");
                Assert.That(materialStorage.GetMaterialAmount(fabricator, "Plastic"), Is.EqualTo(300),
                    "cancelled fabrication must not consume plastic");
            });

            Assert.That(ui.IsUiOpen(fabricator, ShipWeaponFabricatorUiKey.Key, actor), Is.False,
                "losing power must close the fabricator UI");
            entMan.EventBus.RaiseLocalEvent(fabricator, new ActivateInWorldEvent(actor, fabricator, true), true);
            Assert.That(ui.IsUiOpen(fabricator, ShipWeaponFabricatorUiKey.Key, actor), Is.False,
                "unpowered fabricator UI must not open");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AmmoBlueprintFabricatesAmmoBox()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var compFact = server.ResolveDependency<IComponentFactory>();
        var materialStorage = server.System<SharedMaterialStorageSystem>();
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
            var power = entMan.GetComponent<ApcPowerReceiverComponent>(fabricator);
            power.NeedsPower = false;
            power.Powered = true;

            var boardProto = protoMan.Index<EntityPrototype>("MiniShuttleMachineGunAmmoCircuitboard");
            Assert.That(boardProto.TryGetComponent<ShipWeaponBlueprintComponent>(out var blueprint, compFact), Is.True);
            foreach (var (material, amount) in blueprint!.Materials)
                Assert.That(materialStorage.TryChangeMaterialAmount(fabricator, material.Id, amount), Is.True,
                    $"test setup: {material.Id}");

            board = entMan.SpawnEntity("MiniShuttleMachineGunAmmoCircuitboard", map.GridCoords);
            var coords = entMan.GetComponent<TransformComponent>(fabricator).Coordinates;
            entMan.EventBus.RaiseLocalEvent(fabricator, new InteractUsingEvent(actor, board, fabricator, coords), true);
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<ShipWeaponFabricatorComponent>(fabricator).Fabricating, Is.True,
                "ammo blueprint must start fabrication"));

        await server.WaitRunTicks(200);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ShipWeaponFabricatorComponent>(fabricator);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Fabricating, Is.False, "ammo fabrication must finish");
                Assert.That(entMan.Deleted(board) || entMan.IsQueuedForDeletion(board), Is.True,
                    "ammo blueprint must be consumed");
            });

            EntityUid? box = null;
            var query = entMan.EntityQueryEnumerator<ShuttleTurretAmmoComponent>();
            while (query.MoveNext(out var uid, out var ammo))
            {
                if (entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID != "MiniShuttleMachineGunAmmo")
                    continue;

                box = uid;
                Assert.That(ammo.AmmoCount, Is.EqualTo(500), "fabricated box must hold 500 rounds");
                break;
            }

            Assert.That(box, Is.Not.Null, "fabricator must spawn the ammo box directly");
        });

        await pair.CleanReturnAsync();
    }
}
