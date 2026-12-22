// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Mini;
using Content.Server.Administration.Managers;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Stunnable;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Upload;
using System.IO;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class FateBookTest : InteractionTest
{
    [Test]
    public async Task UploadThenBlindStunAndThrow()
    {
        const string id = "MiniFateBook";
        var clientPrototypes = Client.ResolveDependency<IPrototypeManager>();
        Assert.That(ProtoMan.TryIndex<EntityPrototype>(id, out _), Is.False);
        Assert.That(clientPrototypes.TryIndex<EntityPrototype>(id, out _), Is.False);

        using var reader = new StreamReader(typeof(FateBookTest).Assembly.GetManifestResourceStream(id + ".yml")!);
        var yaml = reader.ReadToEnd();
        var admins = Server.ResolveDependency<IAdminManager>();
        await Server.WaitPost(() => admins.PromoteHost(ServerSession));
        await RunTicks(5);
        var loader = Client.ResolveDependency<IGamePrototypeLoadManager>();
        await Client.WaitPost(() => loader.SendGamePrototype(yaml));
        await RunTicks(25);
        Assert.That(ProtoMan.TryIndex<EntityPrototype>(id, out _), Is.True);
        Assert.That(clientPrototypes.Index<EntityPrototype>(id).HideSpawnMenu, Is.False);

        var mob = await SpawnTarget("MobHuman");
        await PlaceInHands(id);
        await Interact();
        await UseInHand();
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
