// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._NF.GameTicking.Rules.Components;
using Content.Server._NF.Pirate.Components;
using Content.Server._NF.Roles.Components;
using Content.Server.Access.Components;
using Content.Server.Antag;
using Content.Server.Antag.Components;
using Content.Server.GameTicking;
using Content.Server.Jobs;
using Content.Server.Mind;
using Content.Server.Objectives.Components;
using Content.Server.Roles;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Access;
using Content.Shared.Clothing;
using Content.Shared.Mind;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.PDA;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.StatusIcon;
using Robust.Shared.GameObjects;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Pirate;

[TestFixture]
public sealed class PirateRolesTest
{
    private static readonly ProtoId<JobPrototype> Crew = "NFPirate";
    private static readonly ProtoId<JobPrototype> Captain = "NFPirateCaptain";
    private static readonly ProtoId<JobPrototype> FirstMate = "NFPirateFirstMate";
    private static readonly ProtoId<NpcFactionPrototype> NanoTrasenFaction = "NanoTrasen";
    private static readonly ProtoId<NpcFactionPrototype> PirateFaction = "NFPirate";

    private static readonly (string Job, string Icon, string AutoComponent, string Pda, string Uplink)[] Jobs =
    {
        ("NFPirateCaptain", "JobIconNFPirateCaptain", "AutoPirateCaptain", "NFPirateCaptainPDA", "BasePirateUplinkRadioPirateCaptain"),
        ("NFPirateFirstMate", "JobIconNFPirateFirstMate", "AutoPirateFirstMate", "NFPirateFirstMatePDA", "BasePirateUplinkPirateCrew"),
        ("NFPirate", "JobIconNFPirate", "AutoPirate", "NFPiratePDA", "BasePirateUplinkPirateCrew"),
    };

    private static readonly Dictionary<string, (string Group, string Loadout, string Slot, string Entity)[]> DefaultLoadouts = new()
    {
        ["NFPirateCaptain"] = new (string Group, string Loadout, string Slot, string Entity)[]
        {
            ("PirateCaptainHead", "PirateHat", "head", "ClothingHeadHatPirate"),
            ("PirateJumpsuit", "PirateUniform", "jumpsuit", "ClothingUniformJumpsuitPirate"),
            ("PirateBackpack", "PirateLeatherSatchel", "back", "ClothingBackpackSatchelLeather"),
            ("PirateCaptainOuterClothing", "PirateCoat", "outerClothing", "ClothingOuterCoatPirate"),
            ("PirateShoes", "PirateLaceupShoes", "shoes", "ClothingShoesBootsLaceup"),
        },
        ["NFPirateFirstMate"] = new (string Group, string Loadout, string Slot, string Entity)[]
        {
            ("PirateFirstMateHead", "PirateTricorn", "head", "ClothingHeadHatPirateTricord"),
            ("PirateJumpsuit", "PirateUniform", "jumpsuit", "ClothingUniformJumpsuitPirate"),
            ("PirateBackpack", "PirateLeatherSatchel", "back", "ClothingBackpackSatchelLeather"),
            ("PirateFirstMateOuterClothing", "GentleCoat", "outerClothing", "ClothingOuterCoatGentle"),
            ("PirateShoes", "PirateLaceupShoes", "shoes", "ClothingShoesBootsLaceup"),
        },
        ["NFPirate"] = new (string Group, string Loadout, string Slot, string Entity)[]
        {
            ("PirateJumpsuit", "PirateUniform", "jumpsuit", "ClothingUniformJumpsuitPirate"),
            ("PirateBackpack", "PirateLeatherSatchel", "back", "ClothingBackpackSatchelLeather"),
            ("PirateShoes", "PirateLaceupShoes", "shoes", "ClothingShoesBootsLaceup"),
        },
    };

    [Test]
    public async Task PiratePrototypesAndDefinitionSelectionAreWired()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var compFact = server.ResolveDependency<IComponentFactory>();
        var antag = server.System<AntagSelectionSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            // Jobs, starting gear, role loadouts and job specials.
            foreach (var (jobId, icon, autoComp, pda, uplink) in Jobs)
            {
                Assert.That(protoMan.TryIndex<JobPrototype>(jobId, out var job), Is.True, $"Job {jobId} must exist.");
                Assert.That(job!.SetPreference, Is.True, $"{jobId} must be a selectable preference job.");
                Assert.That(job.Icon.Id, Is.EqualTo(icon), $"{jobId} must use {icon}.");
                Assert.That(job.Access, Does.Contain(new ProtoId<AccessLevelPrototype>("Pirate")),
                    $"{jobId} must use the Pirate access level.");
                Assert.That(protoMan.HasIndex<JobIconPrototype>(icon), Is.True, $"Job icon {icon} must exist.");

                Assert.That(job.StartingGear, Is.Not.Null, $"{jobId} must have starting gear.");
                var gear = protoMan.Index<StartingGearPrototype>(job.StartingGear!.Value);
                Assert.That(gear.Equipment["id"], Is.EqualTo(new EntProtoId(pda)), $"{jobId} must carry {pda}.");
                Assert.That(gear.Equipment["pocket1"], Is.EqualTo(new EntProtoId(uplink)), $"{jobId} must carry {uplink}.");
                Assert.That(gear.Storage.TryGetValue("back", out var back), Is.True, $"{jobId} must fill the backpack.");
                Assert.That(back, Does.Contain(new EntProtoId("AppraisalTool")));

                // Configurable clothing lives in the role loadout; leaving it in startingGear would overwrite the player's choice.
                foreach (var slot in new[] { "jumpsuit", "head", "outerClothing", "shoes", "back" })
                {
                    Assert.That(gear.Equipment.ContainsKey(slot), Is.False,
                        $"{jobId} must not equip {slot} in startingGear, it would override the loadout.");
                }

                var roleLoadoutId = LoadoutSystem.GetJobPrototype(jobId);
                Assert.That(protoMan.TryIndex<RoleLoadoutPrototype>(roleLoadoutId, out var roleLoadout), Is.True,
                    $"{jobId} must have a role loadout ({roleLoadoutId}).");

                var defaultLoadout = new RoleLoadout(roleLoadoutId);
                defaultLoadout.SetDefault(new HumanoidCharacterProfile(), null, protoMan);

                foreach (var (group, loadoutId, slot, entity) in DefaultLoadouts[jobId])
                {
                    Assert.That(roleLoadout!.Groups, Does.Contain(new ProtoId<LoadoutGroupPrototype>(group)),
                        $"{jobId} must include the {group} loadout group.");
                    Assert.That(defaultLoadout.SelectedLoadouts.TryGetValue(group, out var selected), Is.True,
                        $"{jobId} must select a default loadout for {group}.");
                    Assert.That(selected!.Select(l => l.Prototype.Id), Is.EquivalentTo(new[] { loadoutId }),
                        $"{jobId} must default to {loadoutId} in {group}.");

                    var loadoutProto = protoMan.Index<LoadoutPrototype>(loadoutId);
                    Assert.That(loadoutProto.Equipment.TryGetValue(slot, out var item), Is.True,
                        $"{loadoutId} must equip {slot}.");
                    Assert.That(item, Is.EqualTo(new EntProtoId(entity)),
                        $"{loadoutId} must equip {entity} in {slot}.");
                }

                var specials = job.Special.OfType<AddComponentSpecial>().ToList();
                Assert.That(specials.Any(s => s.Components.ContainsKey(autoComp)), Is.True,
                    $"{jobId} must add the {autoComp} job component.");

                var pdaProto = protoMan.Index<EntityPrototype>(pda);
                Assert.That(pdaProto.TryGetComponent<PdaComponent>(out var pdaComp, compFact), Is.True);
                Assert.That(pdaComp!.IdCard, Is.EqualTo(new EntProtoId($"{jobId}IDCard")));

                var cardId = $"{jobId}IDCard";
                Assert.That(protoMan.TryIndex<EntityPrototype>(cardId, out var cardProto), Is.True,
                    $"ID card {cardId} must exist.");
                Assert.That(cardProto!.TryGetComponent<PresetIdCardComponent>(out var preset, compFact), Is.True,
                    $"ID card {cardId} must be a preset card.");
                Assert.That(preset!.JobName?.Id, Is.EqualTo(jobId));
            }

            // Department.
            var pirates = protoMan.Index<DepartmentPrototype>("Pirates");
            Assert.That(pirates.Roles, Is.EquivalentTo(new[] { Captain, FirstMate, Crew }));

            // Antag prototypes and mind roles.
            var mindRoles = new (string MindRole, string Antag)[]
            {
                ("MindRoleNFPirate", "NFPirate"),
                ("MindRoleNFPirateFirstMate", "NFPirateFirstMate"),
                ("MindRoleNFPirateCaptain", "NFPirateCaptain"),
            };
            foreach (var (mindRoleId, antagId) in mindRoles)
            {
                Assert.That(protoMan.HasIndex<AntagPrototype>(antagId), Is.True, $"Antag {antagId} must exist.");
                var mindRoleProto = protoMan.Index<EntityPrototype>(mindRoleId);
                Assert.That(mindRoleProto.TryGetComponent<MindRoleComponent>(out var mindRole, compFact), Is.True,
                    $"{mindRoleId} must have a MindRole component.");
                Assert.That(mindRole!.Antag, Is.True);
                Assert.That(mindRole.AntagPrototype?.Id, Is.EqualTo(antagId));
                Assert.That(mindRole.RoleType?.Id, Is.EqualTo("NFPirate"));
                Assert.That(mindRoleProto.TryGetComponent<NFPirateRoleComponent>(out _, compFact), Is.True,
                    $"{mindRoleId} must have the NFPirateRole component.");
            }

            // Objectives must only apply to pirate minds.
            foreach (var objectiveId in new[] { "NFPiratePlunderObjective", "NFPirateBountyObjective" })
            {
                var objectiveProto = protoMan.Index<EntityPrototype>(objectiveId);
                Assert.That(objectiveProto.TryGetComponent<RoleRequirementComponent>(out var requirement, compFact), Is.True,
                    $"{objectiveId} must require a pirate role.");
                Assert.That(requirement!.Roles, Does.Contain("NFPirateRole"));
                Assert.That(objectiveProto.TryGetComponent<FreeObjectiveComponent>(out _, compFact), Is.True);
            }

            // Faction relations: NanoTrasen and pirates are hostile both ways.
            var nanoTrasen = protoMan.Index<NpcFactionPrototype>("NanoTrasen");
            var pirateFaction = protoMan.Index<NpcFactionPrototype>("NFPirate");
            Assert.That(nanoTrasen.Hostile, Does.Contain(PirateFaction));
            Assert.That(pirateFaction.Hostile, Does.Contain(NanoTrasenFaction));

            // Rule prototype: NFPirateRule + AntagSelection + AntagObjectives.
            var ruleProto = protoMan.Index<EntityPrototype>("NFPirate");
            Assert.That(ruleProto.TryGetComponent<NFPirateRuleComponent>(out _, compFact), Is.True);
            Assert.That(ruleProto.TryGetComponent<AntagObjectivesComponent>(out var objectives, compFact), Is.True);
            Assert.That(objectives!.Objectives.Select(o => (string) o),
                Is.EquivalentTo(new[] { "NFPiratePlunderObjective", "NFPirateBountyObjective" }));
            Assert.That(ruleProto.TryGetComponent<AntagSelectionComponent>(out _, compFact), Is.True);

            // Reliable definition selection: the target entity picks its definition by whitelist,
            // regardless of which definitions were used before.
            var ruleUid = entMan.SpawnEntity("NFPirate", map.GridCoords);
            var selection = entMan.GetComponent<AntagSelectionComponent>(ruleUid);
            Entity<AntagSelectionComponent> rule = (ruleUid, selection);

            var crewEnt = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.EnsureComponent<AutoPirateComponent>(crewEnt);
            var firstMateEnt = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.EnsureComponent<AutoPirateFirstMateComponent>(firstMateEnt);
            var captainEnt = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.EnsureComponent<AutoPirateCaptainComponent>(captainEnt);
            var plainEnt = entMan.SpawnEntity("MobHuman", map.GridCoords);

            var captainDef = antag.GetMatchingAntagDefinition(rule, captainEnt);
            Assert.That(captainDef, Is.Not.Null, "Captain entity must match a pirate definition.");
            Assert.That(captainDef!.Value.Whitelist?.Components, Does.Contain("AutoPirateCaptain"));
            Assert.That(captainDef.Value.MindRoles, Does.Contain(new EntProtoId("MindRoleNFPirateCaptain")));

            var firstMateDef = antag.GetMatchingAntagDefinition(rule, firstMateEnt);
            Assert.That(firstMateDef, Is.Not.Null, "First mate entity must match a pirate definition.");
            Assert.That(firstMateDef!.Value.Whitelist?.Components, Does.Contain("AutoPirateFirstMate"));
            Assert.That(firstMateDef.Value.MindRoles, Does.Contain(new EntProtoId("MindRoleNFPirateFirstMate")));

            var crewDef = antag.GetMatchingAntagDefinition(rule, crewEnt);
            Assert.That(crewDef, Is.Not.Null, "Crew entity must match the catchall pirate definition.");
            Assert.That(crewDef!.Value.Whitelist, Is.Null);
            Assert.That(crewDef.Value.MindRoles, Does.Contain(new EntProtoId("MindRoleNFPirate")));

            var plainDef = antag.GetMatchingAntagDefinition(rule, plainEnt);
            Assert.That(plainDef, Is.Not.Null, "The crew definition must be a catchall for admin verbs.");
            Assert.That(plainDef!.Value.Whitelist, Is.Null);

            // TryGetNextAvailableDefinition also filters by targetEntity whitelist/blacklist.
            Assert.That(antag.TryGetNextAvailableDefinition(rule, out var nextCaptain, targetEntity: captainEnt), Is.True);
            Assert.That(nextCaptain!.Value.Whitelist?.Components, Does.Contain("AutoPirateCaptain"));
            Assert.That(antag.TryGetNextAvailableDefinition(rule, out var nextFirstMate, targetEntity: firstMateEnt), Is.True);
            Assert.That(nextFirstMate!.Value.Whitelist?.Components, Does.Contain("AutoPirateFirstMate"));
            Assert.That(antag.TryGetNextAvailableDefinition(rule, out var nextCrew, targetEntity: crewEnt), Is.True);
            Assert.That(nextCrew!.Value.Whitelist, Is.Null);

            // Drop the temporary rule entity so later tests start a real game rule.
            entMan.DeleteEntity(ruleUid);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PirateFirstMateSpawnBecomesAntagWithFactionAndObjectives()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var spawning = server.System<StationSpawningSystem>();
        var mindSys = server.System<MindSystem>();
        var roleSys = server.System<RoleSystem>();
        var factionSys = server.System<NpcFactionSystem>();
        var ticker = server.System<GameTicker>();
        var session = pair.Player!;

        EntityUid firstMateMob = default;
        EntityUid crewMob = default;
        EntityUid captainMob = default;
        EntityUid mindId = default;
        EntityUid coveGrid = default;
        var firstMateSpawn = default(EntityCoordinates);

        await server.WaitPost(() =>
        {
            var mapLoader = server.System<MapLoaderSystem>();
            var mapSys = server.System<SharedMapSystem>();
            mapSys.CreateMap(out var coveMapId);
            Assert.That(mapLoader.TryLoadGrid(coveMapId, new ResPath("/Maps/_NF/POI/cove.yml"), out var grid),
                Is.True, "Pirate Cove map must load.");
            coveGrid = grid!.Value.Owner;

            var query = entMan.EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
            var foundSpawn = false;
            while (query.MoveNext(out _, out var spawn, out var xform))
            {
                if (xform.GridUid != coveGrid || spawn.Job != FirstMate)
                    continue;

                firstMateSpawn = xform.Coordinates;
                foundSpawn = true;
                break;
            }
            Assert.That(foundSpawn, Is.True, "Pirate Cove must have a first mate spawn marker.");
        });

        await pair.RunTicksSync(5);

        await server.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.Random();
            firstMateMob = spawning.SpawnPlayerMob(firstMateSpawn, FirstMate, profile, station: null);
            crewMob = spawning.SpawnPlayerMob(map.GridCoords, Crew, profile, station: null);
            captainMob = spawning.SpawnPlayerMob(map.GridCoords, Captain, profile, station: null);

            mindId = mindSys.CreateMind(session.UserId, "Pirate");
            mindSys.SetUserId(mindId, session.UserId);
            mindSys.TransferTo(mindId, firstMateMob);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<AutoPirateFirstMateComponent>(firstMateMob), Is.True);
            Assert.That(entMan.HasComponent<AutoPirateComponent>(crewMob), Is.True);
            Assert.That(entMan.HasComponent<AutoPirateCaptainComponent>(captainMob), Is.True);
            Assert.That(entMan.HasComponent<AutoPirateCaptainComponent>(firstMateMob), Is.False);
            Assert.That(entMan.GetComponent<TransformComponent>(firstMateMob).GridUid, Is.EqualTo(coveGrid),
                "Pirate first mate must spawn on the Pirate Cove grid.");

            var mind = entMan.GetComponent<MindComponent>(mindId);
            Assert.That(mind.OwnedEntity, Is.EqualTo(firstMateMob));
            Assert.That(roleSys.MindIsAntagonist(mindId), Is.True, "Pirate first mate must be an antagonist.");
            Assert.That(roleSys.MindHasRole<NFPirateRoleComponent>(mindId), Is.True,
                "Pirate first mate must have the NFPirateRole mind role.");

            var antagPrototypes = mind.MindRoleContainer.ContainedEntities
                .Select(roleEnt => entMan.GetComponent<MindRoleComponent>(roleEnt).AntagPrototype)
                .Where(p => p != null)
                .Select(p => p!.Value)
                .ToList();
            Assert.That(antagPrototypes, Does.Contain(new ProtoId<AntagPrototype>("NFPirateFirstMate")));
            Assert.That(antagPrototypes, Does.Not.Contain(new ProtoId<AntagPrototype>("NFPirateCaptain")));

            Assert.That(factionSys.IsMember(firstMateMob, PirateFaction), Is.True);
            Assert.That(factionSys.IsMember(firstMateMob, NanoTrasenFaction), Is.False);
            Assert.That(factionSys.IsFactionHostile(NanoTrasenFaction, firstMateMob), Is.True);

            Assert.That(ticker.GetActiveGameRules().Any(rule => entMan.HasComponent<NFPirateRuleComponent>(rule)),
                Is.True, "The NFPirate game rule must be started on demand.");

            var objectives = mind.Objectives
                .Select(objective => entMan.GetComponent<MetaDataComponent>(objective).EntityPrototype?.ID)
                .ToList();
            Assert.That(objectives, Does.Contain("NFPiratePlunderObjective"));
            Assert.That(objectives, Does.Contain("NFPirateBountyObjective"));
        });

        await pair.CleanReturnAsync();
    }
}
