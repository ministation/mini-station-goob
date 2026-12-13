// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.DeviceLinking.Systems;
using Content.Shared.DeviceLinking;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.DeviceLinking;

/// <summary>
/// Reproduces the production line "system.device_link: Device sink ... source list contains invalid entity: ... (MobFeroxi)".
/// An inner-body tech anomaly on a player pulsed and called SaveLinks on a nearby device. The device vetoed the
/// link attempt, so no link was stored, but the sink still registered the player as a linked source. When the
/// anomaly ended and the player (still alive) lost its injected device link source, the sink kept that stale
/// reference and reported the live entity as an invalid source when the sink was deleted.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedDeviceLinkSystem))]
public sealed class DeviceLinkVetoedSaveLinksTest
{
    private const string SourceProtoId = "DeviceLinkVetoedSaveLinksSource";
    private const string SinkProtoId = "DeviceLinkVetoedSaveLinksSink";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {SourceProtoId}
  components:
  - type: DeviceLinkSource
    ports:
    - Pulse
- type: entity
  id: {SinkProtoId}
  components:
  - type: DeviceLinkSink
    ports:
    - ShuttleDroneReceiver
  - type: DroneConsole
    components:
    - type: Shuttle
";

    [Test]
    public async Task VetoedSaveLinksDoesNotRegisterSourceOnSink()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var deviceLinkSys = server.System<DeviceLinkSystem>();

        await server.WaitAssertion(() =>
        {
            mapSys.CreateMap(out var mapId);
            var grid = mapSys.CreateGridEntity(mapId);
            mapSys.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(1));
            var coords = new EntityCoordinates(grid.Owner, 0, 0);

            var source = entMan.SpawnEntity(SourceProtoId, coords);
            var sink = entMan.SpawnEntity(SinkProtoId, coords);
            Assert.That(entMan.TryGetComponent<DeviceLinkSourceComponent>(source, out var sourceComp));
            Assert.That(entMan.TryGetComponent<DeviceLinkSinkComponent>(sink, out var sinkComp));

            // The drone console vetoes the link attempt, so SaveLinks stores nothing for it.
            deviceLinkSys.SaveLinks(null, source, sink, [("Pulse", "ShuttleDroneReceiver")], sourceComp, sinkComp);

            Assert.That(sourceComp.LinkedPorts, Is.Empty, "The vetoed link must not be stored");
            Assert.That(sinkComp.LinkedSources, Does.Not.Contain(source),
                "A vetoed SaveLinks must not register the source in the sink's LinkedSources");

            // The anomaly ends: the injected source component is removed from the still alive entity.
            entMan.RemoveComponent<DeviceLinkSourceComponent>(source);
            Assert.That(sinkComp.LinkedSources, Does.Not.Contain(source),
                "Removing the source component must not leave a stale source on the sink");

            entMan.DeleteEntity(sink);

            mapSys.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }
}
