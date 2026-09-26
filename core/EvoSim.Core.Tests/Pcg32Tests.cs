using EvoSim.Core.Random;

namespace EvoSim.Core.Tests;

public class Pcg32Tests
{
    [Fact]
    public void MatchesReferenceImplementation()
    {
        // pcg32_srandom_r(&rng, 42u, 54u) from the reference pcg32-demo.
        var rng = new Pcg32(42, 54);
        uint[] expected = { 0xa15c02b7, 0x7b47f409, 0xba1d3330, 0x83d2f293, 0xbfa4784b, 0xcbed606e };
        foreach (uint e in expected) Assert.Equal(e, rng.NextUInt());
    }

    [Fact]
    public void SameSeedGivesSameSequence()
    {
        var a = new Pcg32(7);
        var b = new Pcg32(7);
        for (int i = 0; i < 1000; i++) Assert.Equal(a.NextUInt(), b.NextUInt());
    }

    [Fact]
    public void NextIntStaysInRange()
    {
        var rng = new Pcg32(3);
        for (int i = 0; i < 10_000; i++)
        {
            int v = rng.NextInt(7);
            Assert.InRange(v, 0, 6);
        }
    }

    [Fact]
    public void GaussianHasUnitVariance()
    {
        var rng = new Pcg32(11);
        const int n = 200_000;
        double sum = 0, sumSq = 0;
        for (int i = 0; i < n; i++)
        {
            double x = rng.NextGaussian();
            sum += x;
            sumSq += x * x;
        }
        double mean = sum / n;
        double variance = sumSq / n - mean * mean;
        Assert.InRange(mean, -0.01, 0.01);
        Assert.InRange(variance, 0.98, 1.02);
    }
}
