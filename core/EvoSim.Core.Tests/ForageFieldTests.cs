using System.Numerics;
using EvoSim.Core.Animals;
using EvoSim.Core.Brains;
using EvoSim.Core.Environment;
using EvoSim.Core.Random;

namespace EvoSim.Core.Tests;

public class ForageFieldTests
{
    [Fact]
    public void RawRowZeroIsTheNorthEdge()
    {
        // 2x2 cells over 100 m: north row 10 and 20 g/m², south row 30 and 40 g/m².
        byte[] raw = { 10, 0, 20, 0, 30, 0, 40, 0 };
        var field = ForageField.FromR16(raw, 2, 100f, 1f);
        Assert.Equal(10f, field.CapacityAt(new Vector2(25, 75)));
        Assert.Equal(20f, field.CapacityAt(new Vector2(75, 75)));
        Assert.Equal(30f, field.CapacityAt(new Vector2(25, 25)));
        Assert.Equal(40f, field.CapacityAt(new Vector2(75, 25)));
    }

    [Fact]
    public void GrazingRemovesBiomassDownToTheResidual()
    {
        var field = ForageField.Uniform(100f, 100f, resolution: 10);  // 10 m cells, 10 kg each
        var p = new Vector2(55, 55);
        Assert.Equal(500f, field.Graze(p, 500f), 3);
        Assert.Equal(95f, field.BiomassAt(p), 3);

        float rest = field.Graze(p, 1e9f);
        Assert.Equal(100f * 100f * (0.95f - ForageField.ResidualFraction), rest, 1);
        Assert.Equal(100f * ForageField.ResidualFraction, field.BiomassAt(p), 3);
        Assert.Equal(0f, field.Graze(p, 10f));
    }

    [Fact]
    public void RegrowthApproachesCapacityWithoutOvershooting()
    {
        var field = ForageField.Uniform(100f, 200f, resolution: 10);
        var p = new Vector2(5, 5);
        field.Graze(p, 1e9f);
        float previous = field.BiomassAt(p);
        for (int day = 0; day < 400; day++)
        {
            for (int minute = 0; minute < 24 * 60; minute += 60) field.Regrow(3600f, 0.05f);
            float now = field.BiomassAt(p);
            Assert.True(now >= previous && now <= 200f);
            previous = now;
        }
        Assert.True(previous > 190f);
    }

    [Fact]
    public void GrazingElkGainEnergyAndDepleteForage()
    {
        var terrain = HeightField.Flat(1000f, 2000f);
        var world = new World(new SimConfig { Seed = 1, InitialElk = 0, InitialWolves = 0 }, terrain,
            ForageField.Uniform(1000f, 150f, resolution: 100));
        int elk = world.Animals.Add(Species.Elk, Sex.Female, new Vector2(500, 500), 250f, 1e8f, 5e8f, 0f, new Pcg32(3));
        world.SetBrain(Species.Elk, new StandAndGraze());
        double forageBefore = world.Forage.TotalKilograms();
        float energyBefore = world.Animals.EnergyJoules[elk];

        for (int i = 0; i < 20 * 600; i++) world.Step();  // ten simulated minutes

        Assert.True(world.Animals.EnergyJoules[elk] > energyBefore);
        Assert.True(world.Forage.TotalKilograms() < forageBefore);
        Assert.True(world.Forage.BiomassAt(new Vector2(500, 500)) < 150f);
    }

    [Fact]
    public void FullReservesStopGrazing()
    {
        var world = new World(new SimConfig { Seed = 1, InitialElk = 0, InitialWolves = 0 }, HeightField.Flat(1000f, 2000f));
        int elk = world.Animals.Add(Species.Elk, Sex.Female, new Vector2(500, 500), 250f, 5e8f, 5e8f, 0f, new Pcg32(3));
        world.SetBrain(Species.Elk, new StandAndGraze());
        double before = world.Forage.TotalKilograms();
        world.Step();
        Assert.Equal(before, world.Forage.TotalKilograms());
    }

    sealed class StandAndGraze : IBrain
    {
        public void Think(World world, int index, ref Intent intent) => intent = new Intent { Activity = Activity.Graze };
    }
}
