// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Linq;
using Content.Server._Mini.AntagTokens;
using Content.Server._Sponsor;
using Content.Shared.Armor;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Preferences.Loadouts.Effects;
using Content.SponsorImplementations.Server;
using NUnit.Framework;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class DonorCustomizationTest
{
    [Test]
    public async Task DonorGearMatchesStandardProtection()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            ArmorComponent Armor(string id) =>
                (ArmorComponent) server.ProtoMan.Index<EntityPrototype>(id).Components["Armor"].Component;

            foreach (var (donor, standard) in new[]
            {
                ("ClothingHatHOSCap", "ClothingHeadHatHoshat"),
                ("ClothingOuterArmorHoSLeather", "ClothingOuterCoatHoSTrench"),
                ("ClothingOuterLightBronnik", "ClothingOuterArmorBasic"),
                ("ClothingOuterCoatLabBlack", "ClothingOuterCoatLab"),
                ("ClothingOuterCleanerJumpsuit", "ClothingOuterWinterJani"),
                ("ClothingOuterMusicianJacket", "ClothingOuterWinterMusician"),
                ("ClothingOuterCookApron", "ClothingOuterWinterChef"),
            })
            {
                var actual = Armor(donor);
                var expected = Armor(standard);
                Assert.That(actual.ArmorCoverage, Is.EquivalentTo(expected.ArmorCoverage), donor);
                Assert.That(actual.TraumaDeductions, Is.EqualTo(expected.TraumaDeductions), donor);
                Assert.That(actual.Modifiers.Coefficients, Is.EqualTo(expected.Modifiers.Coefficients), donor);
                Assert.That(actual.Modifiers.FlatReduction, Is.EqualTo(expected.Modifiers.FlatReduction), donor);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AllDonorGearHasProtection()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var prototypes = server.ProtoMan;
            var group = prototypes.Index<SponsorGroupPrototype>("MiniDonorTier2");
            var donorLoadouts = group.Prototypes.Append("KlePstKit");

            foreach (var id in donorLoadouts)
            {
                Assert.That(prototypes.TryIndex<LoadoutPrototype>(id, out var loadout), Is.True, id);
                Assert.That(loadout!.Equipment, Is.Not.Empty, id);
                foreach (var itemId in loadout.Equipment.Values)
                {
                    Assert.That(prototypes.TryIndex<EntityPrototype>(itemId.Id, out var item), Is.True, itemId.Id);
                    Assert.That(item!.Components.TryGetValue("Armor", out var entry), Is.True, itemId.Id);
                    var armor = (ArmorComponent) entry!.Component;
                    Assert.That(armor.Modifiers.Coefficients, Is.Not.Empty, itemId.Id);
                }
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DonorLoadoutsFollowMiniSponsorLevel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitIdleAsync();
        var session = await server.AddDummySession("DonorCustomizationTest");
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var prototypes = server.ProtoMan;
            var group = prototypes.Index<SponsorGroupPrototype>("MiniDonorTier2");
            Assert.That(group.Prototypes, Is.Not.Empty);

            foreach (var id in group.Prototypes)
            {
                Assert.That(prototypes.TryIndex<LoadoutPrototype>(id, out var loadout), Is.True, id);
                Assert.That(loadout!.Effects.OfType<SponsorLoadoutEffect>().Any(), Is.True, id);
                Assert.That(loadout.Equipment.Keys, Does.Not.Contain("underwear"), id);
            }

            var provider = server.ResolveDependency<ISponsorRecordProvider>()
                .GetSponsorDataProvider<DataBaseSponsorDataProvider>();
            var tokens = server.System<AntagTokenSystem>();
            var userId = session.UserId;

            tokens.SetSponsorLevelOverride(userId, 1);
            Assert.That(provider.GetSponsorInfo(userId), Is.Null);

            tokens.SetSponsorLevelOverride(userId, 2);
            var data = provider.GetSponsorInfo(userId);
            Assert.That(data, Is.Not.Null);
            Assert.That(data!.Prototypes, Is.SupersetOf(group.Prototypes));

            var profile = HumanoidCharacterProfile.Random();
            var role = new RoleLoadout("JobBartender");
            role.SelectedLoadouts["BartenderJumpsuit"] = [new Loadout { Prototype = "BartenderPatron" }];
            profile.SetLoadout(role);

            profile.EnsureValid(session, server.InstanceDependencyCollection, data.Prototypes.ToArray());
            Assert.That(HasPatronLoadout(profile), Is.True);
            Assert.That(provider.GetStoredSponsorInfo(userId), Is.Null);

            tokens.SetSponsorLevelOverride(userId, 1);
            profile.EnsureValid(session, server.InstanceDependencyCollection, []);
            Assert.That(HasPatronLoadout(profile), Is.False);

            tokens.SetSponsorLevelOverride(userId, 5);
            data = provider.GetSponsorInfo(userId);
            Assert.That(data, Is.Not.Null);
            Assert.That(data!.Prototypes, Is.SupersetOf(group.Prototypes));

            tokens.SetSponsorLevelOverride(userId, null);
            Assert.That(provider.GetSponsorInfo(userId), Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    private static bool HasPatronLoadout(HumanoidCharacterProfile profile)
    {
        return profile.Loadouts.TryGetValue("JobBartender", out var role)
               && role.SelectedLoadouts.TryGetValue("BartenderJumpsuit", out var selected)
               && selected.Any(loadout => loadout.Prototype == "BartenderPatron");
    }
}
