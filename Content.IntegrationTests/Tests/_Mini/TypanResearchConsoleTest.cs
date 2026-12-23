// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.IntegrationTests.Pair;
using Content.Server.Research.Components;
using Content.Shared.Radio;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class TypanResearchConsoleTest
{
    [Test]
    public async Task TypanResearchUnlocksAreAnnouncedOnTypanRadio()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var compFact = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var proto = protoMan.Index<EntityPrototype>("MiniComputerResearchAndDevelopment");
            Assert.That(proto.TryGetComponent<ResearchConsoleComponent>(out var console, compFact), Is.True);
            Assert.That(console!.AnnouncementChannel, Is.EqualTo(new ProtoId<RadioChannelPrototype>("Typan")),
                "Typan research unlocks must be announced on the Typan radio channel");
        });
        await pair.CleanReturnAsync();
    }
}
