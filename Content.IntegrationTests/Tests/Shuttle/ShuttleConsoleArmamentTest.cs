// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.DeviceLinking.Components;
using Content.Server.DeviceLinking.Systems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._NF.Shuttles.Events;
using Content.Shared.DeviceLinking;
using Content.Shared.Shuttles.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Shuttle;

/// <summary>
/// Checks that the shuttle console signal button reaches shuttle guns through DeviceLink,
/// and that the railgun prototype loads with its ammo and signal components.
/// </summary>
[TestFixture]
[TestOf(typeof(ShuttleConsoleSystem))]
public sealed class ShuttleConsoleArmamentTest
{
    [Test]
    public async Task ShuttleConsoleSignalFiresLinkedGun()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var deviceLink = server.System<DeviceLinkSystem>();

        EntityUid console = default;
        EntityUid gun = default;
        EntityUid railgun = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var grid = mapSys.CreateGridEntity(mapId);
            mapSys.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(1));
            var coords = new EntityCoordinates(grid.Owner, 0.5f, 0.5f);

            console = entMan.SpawnEntity("ComputerShuttle", coords);
            gun = entMan.SpawnEntity("ShuttleGunKinetic", coords);
            railgun = entMan.SpawnEntity("ShuttleGunRailgun", coords);
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<DeviceLinkSourceComponent>(console, out var source), Is.True);
            Assert.That(source!.Ports, Does.Contain("ShuttleConsoleSender"),
                "The shuttle console must expose the ShuttleConsoleSender source port");
            Assert.That(entMan.TryGetComponent<DeviceLinkSinkComponent>(gun, out var sink), Is.True);
            Assert.That(sink!.Ports, Does.Contain("Trigger"));

            Assert.That(deviceLink.ToggleLink(null, console, gun, "ShuttleConsoleSender", "Trigger", source, sink), Is.True);
            Assert.That(source.Outputs["ShuttleConsoleSender"], Does.Contain(gun));

            var ammo = entMan.GetComponent<BasicEntityAmmoProviderComponent>(gun);
            Assert.That(ammo.Count, Is.EqualTo(5));

            // Mirrors pressing the signal button in the shuttle console UI.
            entMan.EventBus.RaiseLocalEvent(console, new ShuttlePortButtonPressedMessage
            {
                SourcePort = "ShuttleConsoleSender",
                UiKey = ShuttleConsoleUiKey.Key,
            });
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            var ammo = entMan.GetComponent<BasicEntityAmmoProviderComponent>(gun);
            Assert.That(ammo.Count, Is.LessThan(5),
                "Pressing the shuttle console signal button must fire the linked shuttle gun");

            Assert.That(entMan.TryGetComponent<BasicEntityAmmoProviderComponent>(railgun, out var railAmmo), Is.True);
            Assert.That(railAmmo!.Proto, Is.EqualTo("BulletRailgun"));
            Assert.That(railAmmo.Capacity, Is.EqualTo(1));
            Assert.That(entMan.HasComponent<GunSignalControlComponent>(railgun), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
