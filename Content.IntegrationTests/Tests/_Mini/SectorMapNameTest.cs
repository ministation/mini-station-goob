// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.GameTicking.Managers;
using Content.Server.GameTicking;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class SectorMapNameTest
{
    [Test]
    public async Task RoundInfoUsesSectorLabelInsteadOfStationNames()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            InLobby = true,
        });

        var server = pair.Server;
        var client = pair.Client;
        var ticker = server.System<GameTicker>();
        var clientTicker = client.System<ClientGameTicker>();

        await server.WaitPost(() =>
        {
            ticker.SetGamePreset("Secret");
            ticker.UpdateInfoText();
        });

        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            const string sectorName = "СЕКТОР А";
            Assert.That(clientTicker.ServerInfoBlob, Does.Contain(sectorName),
                "the lobby round info must name the map as a neutral sector");
            Assert.That(clientTicker.InGameInfoBlob, Does.Contain(sectorName),
                "the in-game round info must name the map as a neutral sector");
            Assert.That(clientTicker.ServerInfoBlob, Does.Not.Contain("НИКК Тайпан"),
                "the round info must not list the Taipan station as the map name");
            Assert.That(clientTicker.InGameInfoBlob, Does.Not.Contain("НИКК Тайпан"),
                "the in-game round info must not list the Taipan station as the map name");
        });

        await pair.CleanReturnAsync();
    }
}
