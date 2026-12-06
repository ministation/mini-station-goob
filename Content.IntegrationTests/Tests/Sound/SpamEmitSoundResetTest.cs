// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Content.Server.Sound;
using Content.Shared.Sound.Components;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Sound;

/// <summary>
/// A <see cref="SpamEmitSoundComponent"/> whose sound specifier throws used to leave its timer
/// untouched, so the same exception kept firing on every server tick.
/// </summary>
[TestFixture]
[TestOf(typeof(SpamEmitSoundComponent))]
public sealed class SpamEmitSoundResetTest
{
    [Test]
    public async Task BrokenSoundSpecifierStillAdvancesNextSound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();

        var threw = false;
        var nextSound = TimeSpan.Zero;
        var curTime = TimeSpan.Zero;

        await server.WaitPost(() =>
        {
            var spammer = entMan.SpawnEntity(null, map.GridCoords);
            var comp = entMan.AddComponent<SpamEmitSoundComponent>(spammer);
            // Not a rooted resource path: PlayPvs throws while resolving the audio length.
            comp.Sound = new SoundPathSpecifier("BikeHorn");
            // AddComponent may raise MapInit, which pushes NextSound into the future.
            comp.NextSound = TimeSpan.Zero;

            // Drive the system once, the same way the engine does, and swallow the expected
            // exception so the test instance does not treat it as unhandled.
            try
            {
                server.System<EmitSoundSystem>().Update(0.016f);
            }
            catch (ArgumentException)
            {
                threw = true;
            }

            nextSound = comp.NextSound;
            curTime = timing.CurTime;
        });

        await pair.CleanReturnAsync();

        Assert.Multiple(() =>
        {
            Assert.That(threw, Is.True, "the broken sound specifier must still throw");
            Assert.That(nextSound, Is.GreaterThan(curTime),
                "NextSound must advance even when TryEmitSound throws");
        });
    }
}
