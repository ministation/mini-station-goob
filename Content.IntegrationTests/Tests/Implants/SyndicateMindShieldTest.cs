// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Implants;
using Content.Shared.Mindshield.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Implants;

/// <summary>
/// The Syndicate mindshield implant must apply the mindshield component with a red status icon,
/// sync that icon to clients, and remove the component together with the implant.
/// </summary>
[TestFixture]
[TestOf(typeof(MindShieldComponent))]
public sealed class SyndicateMindShieldTest
{
    [Test]
    public async Task ImplantAppliesAndRemovesRedMindshield()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, EnableNetPvs = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid mob = default;
        EntityUid implant = default;

        await server.WaitPost(() =>
        {
            mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player, mob, true);
            var added = server.System<SubdermalImplantSystem>().AddImplant(mob, "SyndicateMindShieldImplant");
            Assert.That(added, Is.Not.Null, "Syndicate mindshield implant must be added");
            implant = added!.Value;
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<MindShieldComponent>(mob, out var comp), Is.True);
            Assert.That(comp!.MindShieldStatusIcon, Is.EqualTo("SyndicateMindShieldIcon"));
        });

        await client.WaitAssertion(() =>
        {
            var clientMob = pair.ToClientUid(mob);
            Assert.That(client.EntMan.TryGetComponent<MindShieldComponent>(clientMob, out var comp), Is.True);
            Assert.That(comp!.MindShieldStatusIcon, Is.EqualTo("SyndicateMindShieldIcon"));
        });

        await server.WaitPost(() => entMan.DeleteEntity(implant));
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<MindShieldComponent>(mob), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
