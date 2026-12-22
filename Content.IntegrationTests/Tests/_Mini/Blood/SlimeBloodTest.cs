// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared.Xenobiology.Components;
using Content.Server.Body.Systems;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Humanoid;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Forensics.Components;
using Content.Shared.Humanoid;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini.Blood;

[TestFixture]
public sealed class SlimeBloodTest
{
    private static readonly ProtoId<ReagentPrototype> SlimeReagent = "Slime";
    private static readonly ProtoId<ReagentPrototype> BloodReagent = "Blood";
    private static readonly Color BloodColor = Color.FromHex("#800000");

    [Test]
    public async Task SlimePersonBleedsSkinColoredSlime()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var bloodstreamSystem = server.System<BloodstreamSystem>();
        var humanoidSystem = server.System<HumanoidAppearanceSystem>();
        var puddleSystem = server.System<PuddleSystem>();
        var solutionContainer = server.System<SharedSolutionContainerSystem>();
        var appearance = server.System<SharedAppearanceSystem>();

        var expectedColor = Color.FromHex("#3366FF");
        EntityUid slime = default;
        await server.WaitPost(() => slime = server.EntMan.SpawnEntity("MobSlimePerson", map.GridCoords));
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var bloodstream = server.EntMan.GetComponent<BloodstreamComponent>(slime);
            AssertBloodReference(GetBloodSolution(solutionContainer, slime, bloodstream), true, "slime person");

            humanoidSystem.SetSkinColor(slime, expectedColor, verify: false);
            Assert.That(bloodstreamSystem.TryBleedOut((slime, bloodstream), FixedPoint2.New(5)), Is.True,
                "slime person should bleed out");
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var puddle = AssertSlimePuddleColor(
                server.EntMan,
                puddleSystem,
                solutionContainer,
                appearance,
                map.Tile,
                expectedColor,
                "slime person");

            var bloodstream = server.EntMan.GetComponent<BloodstreamComponent>(slime);
            Assert.That(bloodstream.BloodColor, Is.Not.Null, "slime person BloodColor should sync to skin color");
            if (bloodstream.BloodColor is { } color)
                AssertColor(color, expectedColor, "slime person BloodColor");

            Assert.That(solutionContainer.TryGetSolution(slime, bloodstream.BloodSolutionName, out _, out var bloodSolution), Is.True,
                "slime person must keep a blood solution");
            Assert.That(HasSlimeReagentColor(bloodSolution, expectedColor, "slime person blood"), Is.True,
                "slime person bloodstream must carry the slime color data");
            var protoMan = server.ResolveDependency<IPrototypeManager>();
            AssertColor(bloodSolution.GetColor(protoMan), expectedColor, "slime person blood solution color");

            var dna = server.EntMan.GetComponent<DnaComponent>(slime).DNA;
            var puddleComp = server.EntMan.GetComponent<PuddleComponent>(puddle);
            Assert.That(solutionContainer.TryGetSolution(puddle, puddleComp.SolutionName, out _, out var puddleSolution), Is.True,
                "slime person puddle must have a solution");
            Assert.That(
                puddleSolution.Contents.Any(c => c.Reagent.Data?.OfType<DnaData>().Any(d => d.DNA == dna) == true),
                Is.True,
                "slime person spill must preserve DNA data");
            Assert.That(HasAnyColorData(puddleSolution), Is.True, "slime person puddle must keep the color override");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task XenobioSlimeBleedsItsSlimeColor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var bloodstreamSystem = server.System<BloodstreamSystem>();
        var puddleSystem = server.System<PuddleSystem>();
        var solutionContainer = server.System<SharedSolutionContainerSystem>();
        var appearance = server.System<SharedAppearanceSystem>();

        var expectedColor = Color.FromHex("#79F6FC");
        await server.WaitPost(() => server.EntMan.SpawnEntity("MobSlimeXenobioBabyBlue", map.GridCoords));
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            var query = server.EntMan.EntityQueryEnumerator<SlimeComponent, BloodstreamComponent>();
            Assert.That(query.MoveNext(out var uid, out var slimeComponent, out var bloodstream), Is.True,
                "xenobio spawn should create a slime with a bloodstream");

            AssertColor(slimeComponent.SlimeColor, expectedColor, "xenobio slime component color");
            AssertBloodReference(GetBloodSolution(solutionContainer, uid, bloodstream), true, "xenobio slime");
            Assert.That(bloodstream.BloodColor, Is.Not.Null, "xenobio slime BloodColor should be set from SlimeColor");
            if (bloodstream.BloodColor is { } color)
                AssertColor(color, expectedColor, "xenobio slime BloodColor");

            Assert.That(bloodstreamSystem.TryBleedOut((uid, bloodstream), FixedPoint2.New(5)), Is.True,
                "xenobio slime should bleed out");
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            AssertSlimePuddleColor(
                server.EntMan,
                puddleSystem,
                solutionContainer,
                appearance,
                map.Tile,
                expectedColor,
                "xenobio slime");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StaticSlimePrototypesBleedTheirOwnColor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var bloodstreamSystem = server.System<BloodstreamSystem>();
        var puddleSystem = server.System<PuddleSystem>();
        var solutionContainer = server.System<SharedSolutionContainerSystem>();
        var appearance = server.System<SharedAppearanceSystem>();

        // DonorPetSlimeBase is abstract, so the concrete base slime and every colored variant are covered here.
        var cases = new (string Proto, string Hex)[]
        {
            ("DonorPetSlime", "#87F798"),
            ("DonorPetSlimeBlue", "#87C1F7"),
            ("DonorPetSlimeYellow", "#F7E587"),
            ("DonorPetSlimeRed", "#F78A87"),
            ("DonorPetSlimePurple", "#C787F7"),
            ("DonorPetSlimeOrange", "#F7C087"),
            ("DonorPetSlimePink", "#F787B3"),
            ("DonorPetSlimeCyan", "#87EFF7"),
            ("DonorPetSlimeTeal", "#87F7DD"),
            ("DonorPetSlimeGrey", "#BAC9DC"),
            ("DonorPetSlimeBlack", "#353260"),
            ("DonorPetSlimeCosmic", "#B6C5FF"),
            ("DonorPetSlimeGold", "#FFC93C"),
            ("MobAdultSlimesBlue", "#37A99F"),
            ("MobAdultSlimesGreen", "#41AB32"),
            ("MobAdultSlimesYellow", "#BCB51D"),
            ("MobSlimesPet", "#CD6EAA"),
        };

        foreach (var (proto, hex) in cases)
        {
            var expectedColor = Color.FromHex(hex);
            EntityUid mob = default;
            EntityUid puddleUid = default;

            await server.WaitPost(() => mob = server.EntMan.SpawnEntity(proto, map.GridCoords));
            await pair.RunTicksSync(2);

            await server.WaitAssertion(() =>
            {
                var bloodstream = server.EntMan.GetComponent<BloodstreamComponent>(mob);
                var bloodSolution = GetBloodSolution(solutionContainer, mob, bloodstream);
                AssertBloodReference(bloodSolution, true, proto);
                Assert.That(bloodstream.BloodColor, Is.Not.Null, $"{proto}: BloodColor must be set");
                if (bloodstream.BloodColor is { } color)
                    AssertColor(color, expectedColor, $"{proto}: BloodColor");
                Assert.That(HasSlimeReagentColor(bloodSolution, expectedColor, $"{proto}: reference"), Is.True,
                    $"{proto}: reference blood must carry the slime color data");

                bloodstreamSystem.SpillAllSolutions((mob, bloodstream));
            });
            await pair.RunTicksSync(2);

            await server.WaitAssertion(() =>
            {
                puddleUid = AssertSlimePuddleColor(
                    server.EntMan,
                    puddleSystem,
                    solutionContainer,
                    appearance,
                    map.Tile,
                    expectedColor,
                    proto);
            });

            await server.WaitPost(() =>
            {
                if (server.EntMan.EntityExists(puddleUid))
                    server.EntMan.DeleteEntity(puddleUid);
                if (server.EntMan.EntityExists(mob))
                    server.EntMan.DeleteEntity(mob);
            });
            await pair.RunTicksSync(2);

            await server.WaitAssertion(() =>
            {
                Assert.That(puddleSystem.TryGetPuddle(map.Tile, out _), Is.False,
                    $"{proto}: puddle must be cleaned up before the next case");
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MixedSlimeColorsInterpolateInPuddle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var bloodstreamSystem = server.System<BloodstreamSystem>();
        var puddleSystem = server.System<PuddleSystem>();
        var solutionContainer = server.System<SharedSolutionContainerSystem>();
        var appearance = server.System<SharedAppearanceSystem>();

        var blue = Color.FromHex("#87C1F7");
        var yellow = Color.FromHex("#F7E587");
        var expectedColor = Color.InterpolateBetween(blue, yellow, 0.5f);

        EntityUid blueMob = default;
        await server.WaitPost(() => blueMob = server.EntMan.SpawnEntity("DonorPetSlimeBlue", map.GridCoords));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var bloodstream = server.EntMan.GetComponent<BloodstreamComponent>(blueMob);
            Assert.That(bloodstreamSystem.TryBleedOut((blueMob, bloodstream), FixedPoint2.New(5)), Is.True);
        });
        await pair.RunTicksSync(2);
        await server.WaitPost(() => server.EntMan.DeleteEntity(blueMob));
        await pair.RunTicksSync(1);

        EntityUid yellowMob = default;
        await server.WaitPost(() => yellowMob = server.EntMan.SpawnEntity("DonorPetSlimeYellow", map.GridCoords));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var bloodstream = server.EntMan.GetComponent<BloodstreamComponent>(yellowMob);
            Assert.That(bloodstreamSystem.TryBleedOut((yellowMob, bloodstream), FixedPoint2.New(5)), Is.True);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(puddleSystem.TryGetPuddle(map.Tile, out var puddle), Is.True,
                "mixed slime spill should create a puddle");
            var puddleComp = server.EntMan.GetComponent<PuddleComponent>(puddle);
            Assert.That(solutionContainer.TryGetSolution(puddle, puddleComp.SolutionName, out _, out var puddleSolution), Is.True,
                "mixed slime puddle must have a solution");
            Assert.That(puddleSolution.Contents.Count(c => c.Reagent.Prototype == SlimeReagent), Is.EqualTo(2),
                "both slime colors should stay as separate Slime entries");
            Assert.That(puddleSolution.GetTotalPrototypeQuantity(BloodReagent), Is.EqualTo(FixedPoint2.Zero),
                "mixed slime puddle must not contain Blood");
            AssertPuddleAppearance(appearance, puddle, expectedColor, "mixed slime puddle");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NonSlimesKeepBlood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var bloodstreamSystem = server.System<BloodstreamSystem>();
        var puddleSystem = server.System<PuddleSystem>();
        var solutionContainer = server.System<SharedSolutionContainerSystem>();
        var appearance = server.System<SharedAppearanceSystem>();

        var cases = new[] { "MobHuman", "DonorPetGoldfish" };
        foreach (var proto in cases)
        {
            EntityUid mob = default;
            EntityUid puddleUid = default;

            await server.WaitPost(() => mob = server.EntMan.SpawnEntity(proto, map.GridCoords));
            await pair.RunTicksSync(2);

            await server.WaitAssertion(() =>
            {
                var bloodstream = server.EntMan.GetComponent<BloodstreamComponent>(mob);
                var bloodSolution = GetBloodSolution(solutionContainer, mob, bloodstream);
                AssertBloodReference(bloodSolution, false, proto);
                Assert.That(bloodstream.BloodColor, Is.Null, $"{proto}: non-slime must not have a blood color override");
                Assert.That(HasAnyColorData(bloodSolution), Is.False,
                    $"{proto}: non-slime reference blood must not carry a color override");
                Assert.That(bloodstreamSystem.TryBleedOut((mob, bloodstream), FixedPoint2.New(5)), Is.True,
                    $"{proto}: non-slime should bleed out");
            });
            await pair.RunTicksSync(2);

            await server.WaitAssertion(() =>
            {
                Assert.That(puddleSystem.TryGetPuddle(map.Tile, out var puddle), Is.True,
                    $"{proto}: expected a puddle");
                AssertPuddleAppearance(appearance, puddle, BloodColor, proto);

                var puddleComp = server.EntMan.GetComponent<PuddleComponent>(puddle);
                Assert.That(solutionContainer.TryGetSolution(puddle, puddleComp.SolutionName, out _, out var puddleSolution), Is.True,
                    $"{proto}: puddle must have a solution");
                Assert.That(puddleSolution.GetTotalPrototypeQuantity(BloodReagent), Is.GreaterThan(FixedPoint2.Zero),
                    $"{proto}: puddle must contain Blood");
                Assert.That(HasAnyColorData(puddleSolution), Is.False,
                    $"{proto}: non-slime puddle must not carry a color override");
                puddleUid = puddle;
            });

            await server.WaitPost(() =>
            {
                if (server.EntMan.EntityExists(puddleUid))
                    server.EntMan.DeleteEntity(puddleUid);
                if (server.EntMan.EntityExists(mob))
                    server.EntMan.DeleteEntity(mob);
            });
            await pair.RunTicksSync(2);
        }

        await pair.CleanReturnAsync();
    }

    private static Solution GetBloodSolution(
        SharedSolutionContainerSystem solutionContainer,
        EntityUid uid,
        BloodstreamComponent bloodstream)
    {
        Assert.That(solutionContainer.TryGetSolution(uid, bloodstream.BloodSolutionName, out _, out var bloodSolution), Is.True,
            $"entity {uid} must have a blood solution");
        return bloodSolution;
    }

    private static void AssertBloodReference(Solution reference, bool shouldBeSlime, string label)
    {
        var slime = reference.GetTotalPrototypeQuantity(SlimeReagent);
        var blood = reference.GetTotalPrototypeQuantity(BloodReagent);

        if (shouldBeSlime)
        {
            Assert.That(slime, Is.GreaterThan(FixedPoint2.Zero), $"{label}: bloodstream must contain Slime");
            Assert.That(blood, Is.EqualTo(FixedPoint2.Zero), $"{label}: bloodstream must not contain Blood");
        }
        else
        {
            Assert.That(blood, Is.GreaterThan(FixedPoint2.Zero), $"{label}: bloodstream must contain Blood");
            Assert.That(slime, Is.EqualTo(FixedPoint2.Zero), $"{label}: bloodstream must not contain Slime");
        }
    }

    private static bool HasAnyColorData(Solution solution)
    {
        return solution.Contents.Any(c => c.Reagent.Data?.Any(d => d is ReagentColorData) == true);
    }

    private static bool HasSlimeReagentColor(Solution solution, Color expected, string label)
    {
        var found = false;
        foreach (var (reagent, _) in solution.Contents)
        {
            if (reagent.Prototype != SlimeReagent)
                continue;

            found = true;
            var colorData = reagent.Data?.OfType<ReagentColorData>().FirstOrDefault();
            Assert.That(colorData, Is.Not.Null, $"{label}: Slime reagent must carry ReagentColorData");
            if (colorData != null)
                AssertColor(colorData.Color, expected, $"{label}: Slime reagent color");
        }

        return found;
    }

    private static EntityUid AssertSlimePuddleColor(
        IEntityManager entMan,
        PuddleSystem puddleSystem,
        SharedSolutionContainerSystem solutionContainer,
        SharedAppearanceSystem appearance,
        TileRef tile,
        Color expected,
        string label)
    {
        Assert.That(puddleSystem.TryGetPuddle(tile, out var puddle), Is.True,
            $"{label}: expected a puddle on the spilled tile");

        var puddleComp = entMan.GetComponent<PuddleComponent>(puddle);
        Assert.That(solutionContainer.TryGetSolution(puddle, puddleComp.SolutionName, out _, out var puddleSolution), Is.True,
            $"{label}: puddle must have a solution");
        Assert.That(HasSlimeReagentColor(puddleSolution, expected, label), Is.True,
            $"{label}: puddle must contain Slime");
        AssertPuddleAppearance(appearance, puddle, expected, label);
        return puddle;
    }

    private static void AssertPuddleAppearance(SharedAppearanceSystem appearance, EntityUid puddle, Color expected, string label)
    {
        Assert.That(appearance.TryGetData(puddle, PuddleVisuals.SolutionColor, out Color color), Is.True,
            $"{label}: puddle must expose a solution color");
        AssertColor(color, expected, $"{label}: puddle appearance color");
    }

    private static void AssertColor(Color actual, Color expected, string label)
    {
        Assert.Multiple(() =>
        {
            Assert.That(actual.R, Is.EqualTo(expected.R).Within(0.002f), $"{label} R");
            Assert.That(actual.G, Is.EqualTo(expected.G).Within(0.002f), $"{label} G");
            Assert.That(actual.B, Is.EqualTo(expected.B).Within(0.002f), $"{label} B");
            Assert.That(actual.A, Is.EqualTo(expected.A).Within(0.002f), $"{label} A");
        });
    }
}
