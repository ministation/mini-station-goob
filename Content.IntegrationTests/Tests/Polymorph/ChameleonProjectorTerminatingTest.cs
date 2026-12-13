// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Polymorph.Components;
using Content.Shared.Polymorph.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Polymorph;

[TestFixture]
[TestOf(typeof(SharedChameleonProjectorSystem))]
public sealed class ChameleonProjectorTerminatingTest
{
    public sealed class TerminatingChameleonTestSystem : EntitySystem
    {
        public EntityUid Target;
        public bool? RevealResult;

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<EntityTerminatingEvent>(OnTerminating);
        }

        private void OnTerminating(ref EntityTerminatingEvent args)
        {
            if (args.Entity.Owner != Target)
                return;

            RevealResult = EntityManager.System<SharedChameleonProjectorSystem>().TryReveal(args.Entity.Owner);
        }
    }

    [Test]
    public async Task RevealWhileUserTerminatingIsIgnored()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        EntityUid user = default;
        await server.WaitPost(() =>
        {
            user = server.EntMan.SpawnEntity("MobDiona", map.GridCoords);
            var projector = server.EntMan.SpawnEntity("ChameleonProjectorNoBattery", map.GridCoords);
            var target = server.EntMan.SpawnEntity("PlushieDiona", map.GridCoords);
            var projectorComp = server.EntMan.GetComponent<ChameleonProjectorComponent>(projector);

            server.System<SharedChameleonProjectorSystem>().Disguise((projector, projectorComp), user, target);
            Assert.That(server.EntMan.HasComponent<ChameleonDisguisedComponent>(user), Is.True);

            server.System<TerminatingChameleonTestSystem>().Target = user;
        });

        await server.WaitPost(() => server.EntMan.QueueDeleteEntity(user));
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
            Assert.That(server.System<TerminatingChameleonTestSystem>().RevealResult, Is.False));

        await pair.CleanReturnAsync();
    }
}
