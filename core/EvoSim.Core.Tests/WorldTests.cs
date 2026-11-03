using EvoSim.Core.Animals;
using EvoSim.Core.Environment;
using EvoSim.Core.Random;

namespace EvoSim.Core.Tests;

public class WorldTests
{
    static HeightField Hills()
    {
        const int n = 65;
        var h = new float[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
            h[y * n + x] = 2000f + 30f * MathF.Sin(x * 0.2f) * MathF.Cos(y * 0.15f);
        return new HeightField(h, n, 2000f);
    }

    static World Run(ulong seed, int ticks)
    {
        var world = new World(new SimConfig { Seed = seed, InitialElk = 40, InitialWolves = 5 }, Hills());
        world.Populate();
        for (int i = 0; i < ticks; i++) world.Step();
        return world;
    }

    [Fact]
    public void SameSeedGivesIdenticalRuns()
    {
        Assert.Equal(Run(123, 2000).ComputeStateHash(), Run(123, 2000).ComputeStateHash());
    }

    [Fact]
    public void DifferentSeedsDiverge()
    {
        Assert.NotEqual(Run(1, 200).ComputeStateHash(), Run(2, 200).ComputeStateHash());
    }

    [Fact]
    public void AnimalsStayInsideTheMap()
    {
        var world = Run(9, 3000);
        for (int i = 0; i < world.Animals.Count; i++)
            Assert.True(world.Terrain.Contains(world.Animals.Position[i]));
    }

    [Fact]
    public void MovingCostsEnergy()
    {
        // A wolf: elk may graze during the run and gain energy.
        var world = Run(4, 0);
        int wolf = Array.IndexOf(world.Animals.Species, Species.Wolf);
        float before = world.Animals.EnergyJoules[wolf];
        for (int i = 0; i < 100; i++) world.Step();
        Assert.True(world.Animals.EnergyJoules[wolf] < before);
    }

    [Fact]
    public void StarvedAnimalsAreRemoved()
    {
        // Nothing to graze, so the last joule is gone within a tick.
        var world = new World(new SimConfig { Seed = 1, InitialElk = 0, InitialWolves = 0 }, Hills(), ForageField.Uniform(2000f, 0f));
        world.Animals.Add(Species.Elk, Sex.Female, new System.Numerics.Vector2(1000, 1000), 250f, 1f, 1e9f, 0f, new Pcg32(1));
        world.Step();
        Assert.Equal(0, world.Animals.Count);
    }
}
