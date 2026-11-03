using System.Numerics;
using EvoSim.Core.Animals;
using EvoSim.Core.Brains;
using EvoSim.Core.Energy;
using EvoSim.Core.Environment;
using EvoSim.Core.Genetics;
using EvoSim.Core.Random;
using EvoSim.Core.Systems;

namespace EvoSim.Core.Tests;

public class LifeTests
{
    const float Size = 2000f;

    static World NewWorld(WaterField water = null, ForageField forage = null, float speedup = 30f) =>
        new World(new SimConfig { Seed = 7, InitialElk = 0, InitialWolves = 0, LifeHistorySpeedup = speedup },
            HeightField.Flat(Size, 2000f), forage, water);

    static int AddAdult(World w, Species species, Sex sex, Vector2 pos, Genome? genome = null, ulong seed = 1)
    {
        var p = w.Profile(species);
        var g = genome ?? Genome.Mean;
        float mass = p.AdultMassOf(sex) * g.Size;
        float capacity = Bioenergetics.ReserveCapacityJoules(mass, p.FatFraction);
        return w.AddAnimal(species, sex, pos, g, mass, capacity * 0.8f, p.MaturityYears * 1.5f * AgingSystem.SecondsPerYear, new Pcg32(seed));
    }

    static void Run(World w, float seconds)
    {
        int ticks = (int)(seconds / w.Config.TickSeconds);
        for (int t = 0; t < ticks; t++) w.Step();
    }

    [Fact]
    public void ThirstyElkWalksToTheLakeAndDrinks()
    {
        var w = NewWorld(WaterField.Lake(Size, new Vector2(1000, 1000), 60f));
        int elk = AddAdult(w, Species.Elk, Sex.Female, new Vector2(1000, 1300));
        w.Animals.WaterLitres[elk] = w.Animals.WaterCapacity[elk] * 0.2f;
        float closest = float.MaxValue;
        for (int t = 0; t < 500f / w.Config.TickSeconds; t++)
        {
            w.Step();
            closest = Math.Min(closest, w.Water.DistanceAt(w.Animals.Position[0]));
        }
        // Once full it wanders off again, so check how close it came rather than where it ended.
        Assert.True(closest <= 3f, $"came no closer than {closest} m to the water");
        Assert.True(w.Animals.WaterLitres[0] > w.Animals.WaterCapacity[0] * 0.8f, "did not refill");
    }

    [Fact]
    public void WithoutWaterAnAnimalDiesOfThirst()
    {
        // The lake is far beyond the elk's reach in the time it has left.
        var w = NewWorld(WaterField.Lake(Size, new Vector2(100, 100), 10f));
        int elk = AddAdult(w, Species.Elk, Sex.Female, new Vector2(1900, 1900));
        w.Animals.WaterLitres[elk] = 0.01f;
        Run(w, 300f);
        Assert.Equal(0, w.Animals.Count);
        Assert.Equal(1, w.Deaths[(int)Species.Elk, (int)DeathCause.Thirst]);
    }

    [Fact]
    public void ElkFleesAWolfInsideItsFlightDistance()
    {
        var w = NewWorld();
        AddAdult(w, Species.Elk, Sex.Female, new Vector2(1000, 1000));
        int wolf = AddAdult(w, Species.Wolf, Sex.Male, new Vector2(1100, 1000));
        w.Animals.EnergyJoules[wolf] = w.Animals.EnergyCapacity[wolf];  // not hungry, so it stays put
        Run(w, 3f);
        Assert.Equal(Activity.Flee, w.Animals.Intent[0].Activity);
        Assert.True(w.Animals.Position[0].X < 1000f, "elk should run away from the wolf to the east");
    }

    [Fact]
    public void GrazingElkMovesOffAnEmptyPatch()
    {
        // Forage only in the northern half: an elk in the south walks to it.
        var capacity = new float[100 * 100];
        for (int row = 0; row < 50; row++)
        for (int col = 0; col < 100; col++)
            capacity[row * 100 + col] = 200f;
        var w = NewWorld(forage: new ForageField(capacity, 100, Size));
        AddAdult(w, Species.Elk, Sex.Female, new Vector2(1000, 950));
        float before = w.Animals.EnergyJoules[0];
        Run(w, 180f);
        Assert.True(w.Forage.BiomassAt(w.Animals.Position[0]) > 0f, "elk stayed on bare ground");
        Assert.True(w.Animals.EnergyJoules[0] > before - 1e6f, "elk should be feeding");
    }

    [Fact]
    public void HungryWolvesKillACalfAndFeedOnTheCarcass()
    {
        var w = NewWorld();
        var p = SpeciesProfile.Elk;
        int calf = w.AddAnimal(Species.Elk, Sex.Female, new Vector2(1050, 1000), Genome.Mean, 30f,
            Bioenergetics.ReserveCapacityJoules(30f, p.FatFraction) * 0.3f, 0f, new Pcg32(3));
        for (int k = 0; k < 3; k++)
        {
            int wolf = AddAdult(w, Species.Wolf, Sex.Male, new Vector2(1000, 990 + k * 10), seed: (ulong)(10 + k));
            w.Animals.EnergyJoules[wolf] = w.Animals.EnergyCapacity[wolf] * 0.3f;
        }
        Run(w, 240f);
        Assert.Equal(1, w.Deaths[(int)Species.Elk, (int)DeathCause.Predation]);
        Assert.Equal(1, w.Kills);
        Assert.True(w.Animals.GutKg.Take(w.Animals.Count).Max() > 0.1f || w.Animals.EnergyJoules.Take(w.Animals.Count).Max() > w.Animals.EnergyCapacity[0] * 0.3f,
            "no wolf ate");
    }

    [Fact]
    public void ReadyPairConceivesAndBirthPassesOnGenes()
    {
        var w = NewWorld(speedup: 365f);
        var mum = new Genome { Size = 1.2f, Speed = 1.2f, Sense = 1.2f, Boldness = 1.2f, Fertility = 1f, Sociability = 1.2f };
        var dad = new Genome { Size = 0.8f, Speed = 0.8f, Sense = 0.8f, Boldness = 0.8f, Fertility = 1f, Sociability = 0.8f };
        int f = AddAdult(w, Species.Elk, Sex.Female, new Vector2(1000, 1000), mum);
        AddAdult(w, Species.Elk, Sex.Male, new Vector2(1002, 1000), dad, seed: 2);
        w.Animals.EnergyJoules[f] = w.Animals.EnergyCapacity[f];
        w.Animals.EnergyJoules[1] = w.Animals.EnergyCapacity[1];

        Run(w, 120f);
        Assert.Equal(1, w.Conceptions);

        // Gestation is 245 life-history days: 0.67 simulated days at speedup 365.
        Run(w, 0.7f * 86400f);
        Assert.True(w.Births[(int)Species.Elk] >= 1, "no birth");
        int child = Array.FindIndex(w.Animals.Generation, 0, w.Animals.Count, g => g == 1);
        Assert.True(child >= 0);
        var g = w.Animals.Genome[child];
        for (int k = 0; k < Genome.GeneCount; k++)
            if (k != 4) Assert.InRange(g[k], 0.6f, 1.45f);  // each gene near one parent's value
        Assert.Equal(w.Animals.Id[0], w.Animals.MotherId[child]);
    }

    [Fact]
    public void GeneticallyDistantAnimalsDoNotMate()
    {
        var w = NewWorld(speedup: 365f);
        var a = Genome.Mean;
        var b = new Genome { Size = 2f, Speed = 2f, Sense = 2f, Boldness = 2f, Fertility = 2f, Sociability = 2f };
        AddAdult(w, Species.Elk, Sex.Female, new Vector2(1000, 1000), a);
        AddAdult(w, Species.Elk, Sex.Male, new Vector2(1002, 1000), b, seed: 2);
        w.Animals.EnergyJoules[0] = w.Animals.EnergyCapacity[0];
        w.Animals.EnergyJoules[1] = w.Animals.EnergyCapacity[1];
        Run(w, 120f);
        Assert.Equal(0, w.Conceptions);
    }

    [Fact]
    public void YoungAnimalsGrowAndMature()
    {
        var w = NewWorld(speedup: 365f);
        var p = SpeciesProfile.Elk;
        int calf = w.AddAnimal(Species.Elk, Sex.Female, new Vector2(1000, 1000), Genome.Mean, p.BirthMassKg,
            Bioenergetics.ReserveCapacityJoules(p.BirthMassKg, p.FatFraction) * 0.9f, 0f, new Pcg32(1));
        Assert.False(w.IsAdult(calf));
        Run(w, 2.2f * 86400f);  // maturity is two life-history years: two simulated days at this speedup
        Assert.Equal(1, w.Animals.Count);
        Assert.True(w.IsAdult(0));
        // At this speedup growth is limited by what the calf can eat in two days, not by age.
        Assert.True(w.Animals.MassKg[0] > 3f * p.BirthMassKg, $"only {w.Animals.MassKg[0]} kg");
    }

    [Fact]
    public void InheritanceAndMutationStayInBounds()
    {
        var rng = new Pcg32(11);
        var a = Genome.Mean;
        var b = Genome.Mean;
        double sum = 0;
        for (int n = 0; n < 2000; n++)
        {
            var c = Genome.Inherit(a, b, ref rng, 0.05f);
            for (int k = 0; k < Genome.GeneCount; k++)
            {
                Assert.InRange(c[k], Genome.MinValue, Genome.MaxValue);
                sum += Math.Log(c[k]);
            }
        }
        // Mutation is symmetric on a log scale, so it does not bias genes up or down.
        Assert.InRange(sum / (2000 * Genome.GeneCount), -0.005, 0.005);
        Assert.Equal(0f, Genome.Distance(a, b));
    }

    [Fact]
    public void FasterGenesCostMoreBasalEnergy()
    {
        var slow = Genome.Mean;
        var fast = Genome.Mean;
        fast.Speed = 1.5f;
        Assert.True(fast.BasalFactor > slow.BasalFactor);
    }
}
