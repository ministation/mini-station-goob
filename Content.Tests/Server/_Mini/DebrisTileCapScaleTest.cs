// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Procedural;
using Content.Shared.Procedural.DungeonGenerators;
using Content.Shared.Procedural.PostGeneration;
using NUnit.Framework;

namespace Content.Tests.Server._Mini;

[TestFixture]
public sealed class DebrisTileCapScaleTest
{
    private static (DungeonConfig Config, NoiseDunGen Noise, BiomeDunGen Biome) CreateConfig()
    {
        var noise = new NoiseDunGen
        {
            TileCap = 500,
            CapStd = 32f,
            Iterations = 7,
            Layers = new List<NoiseDunGenLayer>(),
        };
        var biome = new BiomeDunGen { BiomeTemplate = "SpaceDebrisOre" };
        var config = new DungeonConfig
        {
            Layers = new List<IDunGenLayer> { noise, biome },
            ReserveTiles = true,
            MinCount = 2,
            MaxCount = 3,
            MinOffset = 4,
            MaxOffset = 5,
        };
        return (config, noise, biome);
    }

    [Test]
    public void ScaleOneKeepsNoiseCaps()
    {
        var (config, _, _) = CreateConfig();
        var scaled = ShuttleSystem.ScaleDungeonConfig(config, 1f);
        var noise = (NoiseDunGen) scaled.Layers[0];

        Assert.That(scaled, Is.Not.SameAs(config));
        Assert.That(noise.TileCap, Is.EqualTo(500));
        Assert.That(noise.CapStd, Is.EqualTo(32f));
        Assert.That(noise.Iterations, Is.EqualTo(7));
    }

    [Test]
    public void ScaleTwoDoublesNoiseTileCapAndStd()
    {
        var (config, _, _) = CreateConfig();
        var scaled = ShuttleSystem.ScaleDungeonConfig(config, 2f);
        var noise = (NoiseDunGen) scaled.Layers[0];

        Assert.That(noise.TileCap, Is.EqualTo(1000));
        Assert.That(noise.CapStd, Is.EqualTo(64f));
    }

    [Test]
    public void ScaleClampsTileCapToOne()
    {
        var noise = new NoiseDunGen { TileCap = 1, CapStd = 1f, Layers = new List<NoiseDunGenLayer>() };
        var config = new DungeonConfig { Layers = new List<IDunGenLayer> { noise } };
        var scaled = ShuttleSystem.ScaleDungeonConfig(config, 0.1f);

        Assert.That(((NoiseDunGen) scaled.Layers[0]).TileCap, Is.EqualTo(1));
    }

    [Test]
    public void ScaleKeepsNonNoiseLayersAndConfigFields()
    {
        var (config, _, biome) = CreateConfig();
        var scaled = ShuttleSystem.ScaleDungeonConfig(config, 2f);

        Assert.That(scaled.Layers, Has.Count.EqualTo(2));
        Assert.That(scaled.Layers[1], Is.SameAs(biome));
        Assert.That(scaled.ReserveTiles, Is.EqualTo(config.ReserveTiles));
        Assert.That(scaled.MinCount, Is.EqualTo(config.MinCount));
        Assert.That(scaled.MaxCount, Is.EqualTo(config.MaxCount));
        Assert.That(scaled.MinOffset, Is.EqualTo(config.MinOffset));
        Assert.That(scaled.MaxOffset, Is.EqualTo(config.MaxOffset));
    }

    [Test]
    public void ScaleDoesNotMutateSourceConfig()
    {
        var (config, sourceNoise, _) = CreateConfig();
        var scaled = ShuttleSystem.ScaleDungeonConfig(config, 2f);
        var scaledNoise = (NoiseDunGen) scaled.Layers[0];

        Assert.That(scaledNoise, Is.Not.SameAs(sourceNoise));
        Assert.That(sourceNoise.TileCap, Is.EqualTo(500));
        Assert.That(sourceNoise.CapStd, Is.EqualTo(32f));
        Assert.That(config.Layers, Has.Count.EqualTo(2));
    }

    [Test]
    public void DistanceInterpolatesTileCapScale()
    {
        var group = new DungeonSpawnGroup
        {
            MinimumDistance = 150f,
            MaximumDistance = 2000f,
            TileCapScaleAtMin = 0.6f,
            TileCapScaleAtMax = 2.2f,
        };

        Assert.That(ShuttleSystem.GetTileCapScale(group, 0f), Is.EqualTo(0.6f).Within(0.0001f));
        Assert.That(ShuttleSystem.GetTileCapScale(group, 150f), Is.EqualTo(0.6f).Within(0.0001f));
        Assert.That(ShuttleSystem.GetTileCapScale(group, 2000f), Is.EqualTo(2.2f).Within(0.0001f));
        Assert.That(ShuttleSystem.GetTileCapScale(group, 5000f), Is.EqualTo(2.2f).Within(0.0001f));
        var mid = ShuttleSystem.GetTileCapScale(group, (150f + 2000f) / 2f);
        Assert.That(mid, Is.EqualTo((0.6f + 2.2f) / 2f).Within(0.0001f));
    }

    [Test]
    public void DefaultScalesAreNoOp()
    {
        var group = new DungeonSpawnGroup();

        Assert.That(group.TileCapScaleAtMin, Is.EqualTo(1f));
        Assert.That(group.TileCapScaleAtMax, Is.EqualTo(1f));
        Assert.That(ShuttleSystem.GetTileCapScale(group, 500f), Is.EqualTo(1f));
    }
}