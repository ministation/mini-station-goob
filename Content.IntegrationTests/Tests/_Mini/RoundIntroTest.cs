// SPDX-FileCopyrightText: 2026 cryals (Arcane)
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Client._Mini.RoundIntro;
using Content.Server.Antag;
using Content.Shared._Mini.RoundIntro;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Content.IntegrationTests.Tests.Interaction;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Audio;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class RoundIntroTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    protected override PoolSettings Settings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task DeliveryCapsColleaguesIsolatesStationAndSuppressesBriefing()
    {
        var dummies = await Server.AddDummySessions(23);
        var received = new List<RoundIntroEvent>();
        var spawnedEntities = new List<EntityUid>();
        var wasRoundIntro = Server.CfgMan.GetCVar(CCVars.RoundIntro);
        var sound = new SoundPathSpecifier("/Audio/Ambience/Antag/traitor_start.ogg");

        await Client.WaitPost(() =>
        {
            CEntMan.System<RoundIntroSystem>().IntroReceived += received.Add;
        });

        try
        {
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCVars.RoundIntro, true);

                var minds = SEntMan.System<SharedMindSystem>();
                var meta = SEntMan.System<MetaDataSystem>();
                var coords = SEntMan.GetCoordinates(PlayerCoords);

                var testStation = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                SEntMan.AddComponent<StationDataComponent>(testStation);
                meta.SetEntityName(testStation, "Test Station Omega");
                spawnedEntities.Add(testStation);

                var otherStation = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                SEntMan.AddComponent<StationDataComponent>(otherStation);
                meta.SetEntityName(otherStation, "Foreign Station");
                spawnedEntities.Add(otherStation);

                var viewerProfile = HumanoidCharacterProfile.Random()
                    .WithName("Viewer Crew")
                    .WithGender(Gender.Female);
                meta.SetEntityName(SPlayer, "Viewer Crew");
                var viewerMind = minds.GetOrCreateMind(ServerSession!.UserId);
                minds.TransferTo(viewerMind, SPlayer, ghostCheckOverride: true);

                SEntMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                    SPlayer, ServerSession, "CargoTechnician", false, false, 1, testStation, viewerProfile));

                // Suppress briefing sound during queued intro delivery.
                var queuedBriefing = new AntagBriefingSoundEvent(ServerSession, sound);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref queuedBriefing);
                Assert.That(queuedBriefing.Suppressed, Is.True);

                // 21 same-department colleagues on testStation, 1 foreign-station, 1 foreign-department.
                for (var i = 0; i < dummies.Length; i++)
                {
                    var session = dummies[i];
                    var mob = SEntMan.SpawnEntity("MobHuman", coords);
                    spawnedEntities.Add(mob);
                    var peerName = i switch
                    {
                        21 => "Foreign Station Peer",
                        22 => "Medical Dept Peer",
                        _ => $"Cargo Peer {i + 1:D2}",
                    };
                    meta.SetEntityName(mob, peerName);
                    Server.PlayerMan.JoinGame(session);
                    Server.PlayerMan.SetAttachedEntity(session, mob);
                    var peerMind = minds.GetOrCreateMind(session.UserId);
                    minds.TransferTo(peerMind, mob, ghostCheckOverride: true);

                    var station = i == 21 ? otherStation : testStation;
                    var job = i == 22 ? "MedicalDoctor" : "CargoTechnician";
                    var peerProfile = HumanoidCharacterProfile.Random().WithName(peerName);
                    SEntMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                        mob, session, job, false, false, i + 2, station, peerProfile));
                }
            });

            await Pair.RunTicksSync(5);

            Assert.That(received, Has.Count.EqualTo(1));
            var ev = received[0];
            Assert.Multiple(() =>
            {
                Assert.That(ev.LateJoin, Is.False);
                Assert.That(ev.Name, Is.EqualTo("Viewer Crew"));
                Assert.That(ev.Station, Is.EqualTo("Test Station Omega"));
                Assert.That(ev.Job, Is.EqualTo(new ProtoId<JobPrototype>("CargoTechnician")));
                Assert.That((ev.RevealSound as SoundPathSpecifier)?.Path, Is.EqualTo(sound.Path));
                Assert.That(ev.Colleagues, Has.Length.EqualTo(20));
                Assert.That(ev.ExtraColleagueCount, Is.EqualTo(1));
                Assert.That(ev.Colleagues.Select(c => c.Name), Does.Not.Contain("Foreign Station Peer"));
                Assert.That(ev.Colleagues.Select(c => c.Name), Does.Not.Contain("Medical Dept Peer"));
                Assert.That(ev.Colleagues.All(c => !string.IsNullOrEmpty(c.Appearance.Species.Id)), Is.True);
            });

            await Server.WaitAssertion(() =>
            {
                var midRoundBriefing = new AntagBriefingSoundEvent(ServerSession!, sound);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref midRoundBriefing);
                Assert.That(midRoundBriefing.Suppressed, Is.False);
            });

            // Late join: no colleagues, station name only.
            await Server.WaitPost(() =>
            {
                var minds = SEntMan.System<SharedMindSystem>();
                var coords = SEntMan.GetCoordinates(PlayerCoords);
                var lateMob = SEntMan.SpawnEntity("MobHuman", coords);
                spawnedEntities.Add(lateMob);
                Server.PlayerMan.SetAttachedEntity(ServerSession!, lateMob);
                var mind = minds.GetOrCreateMind(ServerSession!.UserId);
                minds.TransferTo(mind, lateMob, ghostCheckOverride: true);

                var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                SEntMan.AddComponent<StationDataComponent>(station);
                SEntMan.System<MetaDataSystem>().SetEntityName(station, "LateJoin Station");
                spawnedEntities.Add(station);

                var profile = HumanoidCharacterProfile.Random().WithName("Late Joiner");
                SEntMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                    lateMob, ServerSession, "CargoTechnician", true, false, 1, station, profile));
            });

            await Pair.RunTicksSync(4);

            Assert.That(received, Has.Count.EqualTo(2));
            Assert.Multiple(() =>
            {
                Assert.That(received[1].LateJoin, Is.True);
                Assert.That(received[1].Colleagues, Is.Empty);
                Assert.That(received[1].ExtraColleagueCount, Is.EqualTo(0));
                Assert.That(received[1].Station, Is.EqualTo("LateJoin Station"));
            });

            // Disabled CVar emits no intro and does not suppress briefing sound.
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCVars.RoundIntro, false);
                var minds = SEntMan.System<SharedMindSystem>();
                var coords = SEntMan.GetCoordinates(PlayerCoords);
                var thirdMob = SEntMan.SpawnEntity("MobHuman", coords);
                spawnedEntities.Add(thirdMob);
                Server.PlayerMan.SetAttachedEntity(ServerSession!, thirdMob);
                var mind = minds.GetOrCreateMind(ServerSession!.UserId);
                minds.TransferTo(mind, thirdMob, ghostCheckOverride: true);

                var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                SEntMan.AddComponent<StationDataComponent>(station);
                spawnedEntities.Add(station);

                SEntMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                    thirdMob, ServerSession, "CargoTechnician", false, false, 1, station, HumanoidCharacterProfile.Random()));

                var disabledBriefing = new AntagBriefingSoundEvent(ServerSession, sound);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref disabledBriefing);
                Assert.That(disabledBriefing.Suppressed, Is.False);
            });

            await Pair.RunTicksSync(4);
            Assert.That(received, Has.Count.EqualTo(2));
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                CEntMan.System<RoundIntroSystem>().IntroReceived -= received.Add;
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                ui.GetUIController<RoundIntroUIController>().FrameUpdate(new FrameEventArgs(RoundIntroUIController.HardTimeout + 1f));
            });

            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCVars.RoundIntro, wasRoundIntro);
                foreach (var ent in spawnedEntities)
                {
                    if (SEntMan.EntityExists(ent))
                        SEntMan.DeleteEntity(ent);
                }
            });
        }
    }

    [Test]
    public async Task FactionTitlesFollowRole()
    {
        var received = new List<RoundIntroEvent>();
        var spawnedEntities = new List<EntityUid>();
        var wasRoundIntro = Server.CfgMan.GetCVar(CCVars.RoundIntro);

        var expected = new (string Job, string TitleKey)[]
        {
            ("TypanPatrol", "mini-round-intro-typan"),
            ("Passenger", "mini-round-intro-adventurer"),
            ("AdventurerGuildMaster", "mini-round-intro-adventurer"),
            ("AshWalker", "mini-round-intro-ashwalker"),
            ("CargoTechnician", "mini-round-intro-crew"),
            ("Prisoner", "mini-round-intro-katorga"),
            ("BlueshieldOfficer", "mini-round-intro-centcomm"),
            ("ERTLeader", "mini-round-intro-dso"),
            ("NFPirateCaptain", "mini-round-intro-pirate"),
            ("NFPirate", "mini-round-intro-pirate"),
        };

        await Client.WaitPost(() =>
        {
            CEntMan.System<RoundIntroSystem>().IntroReceived += received.Add;
        });

        try
        {
            EntityUid station = default;
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCVars.RoundIntro, true);
                station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                SEntMan.AddComponent<StationDataComponent>(station);
                SEntMan.System<MetaDataSystem>().SetEntityName(station, "Title Station");
                spawnedEntities.Add(station);
            });

            await Client.WaitAssertion(() =>
            {
                var locMan = Client.ResolveDependency<ILocalizationManager>();
                foreach (var (_, titleKey) in expected)
                    Assert.That(locMan.HasString(titleKey), Is.True, $"missing localization key {titleKey}");

                var prototypes = Client.ResolveDependency<IPrototypeManager>();
                var crewTheme = RoundIntroTheme.Resolve(null);
                var crewEvent = new RoundIntroEvent(default, "Crew", "TypanPatrol", null, null, false, null,
                    Array.Empty<RoundIntroColleague>(), 0, "mini-round-intro-typan");
                Assert.That(RoundIntroCard.ResolveTitleText(crewEvent, crewTheme, prototypes),
                    Is.EqualTo(Loc.GetString("mini-round-intro-typan").ToUpperInvariant()),
                    "client must use the server-provided title key");

                var antagEvent = new RoundIntroEvent(default, "Antag", "TypanPatrol", "Traitor", null, false, null,
                    Array.Empty<RoundIntroColleague>(), 0, "mini-round-intro-typan");
                Assert.That(RoundIntroCard.ResolveTitleText(antagEvent, RoundIntroTheme.Resolve(new ProtoId<AntagPrototype>("Traitor")), prototypes),
                    Is.EqualTo(Loc.GetString("mini-round-intro-traitor").ToUpperInvariant()),
                    "antagonist themes must stay above the faction title");

                var fallbackEvent = new RoundIntroEvent(default, "Fallback", "CargoTechnician", null, null, false, null,
                    Array.Empty<RoundIntroColleague>(), 0, string.Empty);
                Assert.That(RoundIntroCard.ResolveTitleText(fallbackEvent, crewTheme, prototypes),
                    Is.EqualTo(Loc.GetString("mini-round-intro-crew").ToUpperInvariant()),
                    "client must fall back to the crew title");
            });

            for (var i = 0; i < expected.Length; i++)
            {
                var (job, titleKey) = expected[i];
                var index = i;
                await Server.WaitPost(() =>
                {
                    var minds = SEntMan.System<SharedMindSystem>();
                    var meta = SEntMan.System<MetaDataSystem>();
                    var coords = SEntMan.GetCoordinates(PlayerCoords);
                    var mob = SEntMan.SpawnEntity("MobHuman", coords);
                    spawnedEntities.Add(mob);
                    meta.SetEntityName(mob, $"Title {job}");
                    Server.PlayerMan.SetAttachedEntity(ServerSession!, mob);
                    var mind = minds.GetOrCreateMind(ServerSession!.UserId);
                    minds.TransferTo(mind, mob, ghostCheckOverride: true);

                    var profile = HumanoidCharacterProfile.Random().WithName($"Title {job}");
                    SEntMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                        mob, ServerSession, job, false, false, index + 1, station, profile));
                });

                await Pair.RunTicksSync(5);

                Assert.That(received, Has.Count.EqualTo(index + 1), $"intro not delivered for {job}");
                Assert.That(received[index].Job, Is.EqualTo(new ProtoId<JobPrototype>(job)), job);
                Assert.That(received[index].TitleLocKey, Is.EqualTo(titleKey), job);
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                CEntMan.System<RoundIntroSystem>().IntroReceived -= received.Add;
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                ui.GetUIController<RoundIntroUIController>().FrameUpdate(new FrameEventArgs(RoundIntroUIController.HardTimeout + 1f));
            });

            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCVars.RoundIntro, wasRoundIntro);
                foreach (var ent in spawnedEntities)
                {
                    if (SEntMan.EntityExists(ent))
                        SEntMan.DeleteEntity(ent);
                }
            });
        }
    }
}
