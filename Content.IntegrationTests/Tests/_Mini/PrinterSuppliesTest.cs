// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Power.Components;
using Content.Shared.Materials;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// A printer has to arrive with a small reserve and accept the paper and toner items players actually have.
/// </summary>
[TestFixture]
public sealed class PrinterSuppliesTest
{
    [Test]
    public async Task PrinterStartsLoadedAndTakesPaperAndToner()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var storageSystem = server.System<SharedMaterialStorageSystem>();

        var toner = server.ProtoMan.Index<MaterialPrototype>("Toner");
        var paper = server.ProtoMan.Index<MaterialPrototype>("Paper");

        EntityUid printer = default;
        EntityUid cartridge = default;
        EntityUid sheets = default;

        await server.WaitPost(() =>
        {
            printer = entMan.SpawnEntity("PrinterDoc", map.GridCoords);
            cartridge = entMan.SpawnEntity("PrinterTonerCartridge", map.GridCoords);
            sheets = entMan.SpawnEntity("SheetPaper", map.GridCoords);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<MaterialStorageComponent>(printer), Is.True, "printer has no material storage");

            var startToner = storageSystem.GetMaterialAmount(printer, toner);
            var startPaper = storageSystem.GetMaterialAmount(printer, paper);
            Assert.That(startToner, Is.GreaterThan(0), "printer should start with a usable toner reserve");
            Assert.That(startPaper, Is.GreaterThan(0), "printer should start with a usable paper reserve");

            // The test map has no APC, so power the machine by hand.
            if (entMan.TryGetComponent<ApcPowerReceiverComponent>(printer, out var power))
                power.Powered = true;

            Assert.That(storageSystem.TryInsertMaterialEntity(printer, cartridge, printer), Is.True, "toner cartridge should fit into the printer");
            Assert.That(storageSystem.GetMaterialAmount(printer, toner), Is.EqualTo(startToner + 100), "a cartridge should add 100 toner");

            var sheetsToAdd = entMan.GetComponent<StackComponent>(sheets).Count * 100;
            Assert.That(storageSystem.TryInsertMaterialEntity(printer, sheets, printer), Is.True, "paper stack should fit into the printer");
            Assert.That(storageSystem.GetMaterialAmount(printer, paper), Is.EqualTo(startPaper + sheetsToAdd), "a paper stack should add 100 paper per sheet");

            Assert.That(storageSystem.TryChangeMaterialAmount(printer, "Toner", -5), Is.True, "print should consume toner");
            Assert.That(storageSystem.TryChangeMaterialAmount(printer, "Paper", -100), Is.True, "print should consume paper");
        });

        await pair.CleanReturnAsync();
    }
}
