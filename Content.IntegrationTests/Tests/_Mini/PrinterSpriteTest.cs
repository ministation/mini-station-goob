// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Client.ResourceManagement;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Sprites are loaded lazily in game, so a broken RSI would only show up as a missing sprite at runtime.
/// Load them here and check the states the printer prototype maps.
/// </summary>
[TestFixture]
public sealed class PrinterSpriteTest
{
    [Test]
    public async Task PrinterSpritesLoad()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        await client.WaitIdleAsync();
        var cache = client.ResolveDependency<IResourceCache>();

        await client.WaitPost(() =>
        {
            var printer = cache.GetResource<RSIResource>(new ResPath("/Textures/_Mini/Structures/Machines/printer.rsi")).RSI;
            Assert.That(printer.TryGetState("icon", out _), Is.True, "printer has no icon state");
            Assert.That(printer.TryGetState("panel", out _), Is.True, "printer has no maintenance panel state");
            Assert.That(printer.TryGetState("building", out var building), Is.True, "printer has no printing animation");
            Assert.That(building!.Delays.Length, Is.EqualTo(14), "printing animation frame count changed");
            Assert.That(printer.TryGetState("inserting", out var inserting), Is.True, "printer has no material animation");
            Assert.That(inserting!.Delays.Length, Is.EqualTo(31), "material animation frame count changed");

            var cartridge = cache.GetResource<RSIResource>(new ResPath("/Textures/_Mini/Objects/Misc/tonercartridge.rsi")).RSI;
            Assert.That(cartridge.TryGetState("icon", out _), Is.True, "toner cartridge has no icon state");
        });

        await pair.CleanReturnAsync();
    }
}
