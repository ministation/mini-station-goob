// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Mini.TypanWar;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._NF.Outposts;

[TestFixture]
public sealed class OutpostPowerTest
{
    [Test]
    public async Task OutpostShieldStaysPoweredWithoutSmes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var power = server.System<SectorDeflectorPowerSystem>();
        var deflector = server.System<SectorDeflectorSystem>();

        await server.WaitAssertion(() =>
        {
            var shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            shield.Outpost = true;
            deflector.RefreshBounds(map.Grid, shield);
            Assert.That(power.TryPower(map.Grid, shield), Is.True,
                "An outpost shield must be powered without any SMES.");
        });

        await server.WaitRunTicks(90);

        await server.WaitAssertion(() =>
        {
            var shield = entMan.GetComponent<SectorDeflectorComponent>(map.Grid);
            Assert.Multiple(() =>
            {
                Assert.That(shield.Powered, Is.True, "An outpost shield must stay powered.");
                Assert.That(shield.SmesCount, Is.EqualTo(0), "The test map has no SMES.");
                Assert.That(power.TryPower(map.Grid, shield), Is.True);
            });
        });

        await pair.CleanReturnAsync();
    }
}
