// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Mini;
using Content.Server._Mini;
using Content.Shared._Mini;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Stunnable;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class FateBookTest : InteractionTest
{
    [Test]
    public async Task BlindStunAndThrow()
    {
        var mob = await SpawnTarget("MobHuman");
        var item = await PlaceInHands(Wrench);
        var uid = ToServer(item);
        await Server.WaitPost(() =>
        {
            SEntMan.AddComponent<FateBookComponent>(uid);
            SUiSys.SetUi(uid, FateBookKey.Main, new InterfaceData(nameof(FateBookBoundUserInterface)));
        });
        await Interact();
        await Server.WaitPost(() => SUiSys.OpenUi(uid, FateBookKey.Main, SPlayer));
        await RunTicks(20);

        async Task Press(string key)
        {
            var text = Client.ResolveDependency<ILocalizationManager>().GetString(key);
            var button = GetControlFromChildren<Button>(b => b.Text == text, GetWindow<FateBookWindow>().Rows);
            await ClickControl(button);
            await RunTicks(15);
        }

        void CheckSight(bool blind)
        {
            Assert.That(SEntMan.GetComponent<BlindableComponent>(ToServer(mob)).IsBlind, Is.EqualTo(blind));
            Assert.That(CEntMan.GetComponent<BlindableComponent>(ToClient(mob)).IsBlind, Is.EqualTo(blind));
        }

        CheckSight(false);
        await Press("fate-blind");
        CheckSight(true);
        await Press("fate-sight");
        CheckSight(false);
        await Press("fate-stun");
        Assert.That(SEntMan.HasComponent<StunnedComponent>(ToServer(mob)), Is.True);
        await RunSeconds(3.5f);
        Assert.That(SEntMan.HasComponent<StunnedComponent>(ToServer(mob)), Is.False);
        await Press("fate-blind");
        CheckSight(true);
        var start = Transform.GetWorldPosition(ToServer(mob));
        await Press("fate-ne");
        var delta = Transform.GetWorldPosition(ToServer(mob)) - start;
        Assert.That(delta.X, Is.GreaterThan(0.5f));
        Assert.That(delta.Y, Is.GreaterThan(0.5f));
        await Press("fate-release");
        CheckSight(false);
    }
}
