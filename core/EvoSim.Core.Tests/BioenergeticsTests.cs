using EvoSim.Core.Energy;

namespace EvoSim.Core.Tests;

public class BioenergeticsTests
{
    [Fact]
    public void KleiberGivesHumanScaleBasalRate()
    {
        // 70 kg mammal: about 80 W at rest.
        Assert.InRange(Bioenergetics.BasalWatts(70f), 78f, 86f);
    }

    [Fact]
    public void BasalRateScalesWithThreeQuarterPower()
    {
        float ratio = Bioenergetics.BasalWatts(160f) / Bioenergetics.BasalWatts(10f);
        Assert.Equal(8f, ratio, 2); // 16^0.75 = 8
    }

    [Fact]
    public void LargerAnimalsMoveMoreCheaplyPerKilogram()
    {
        Assert.True(Bioenergetics.CostOfTransport(250f) < Bioenergetics.CostOfTransport(47f));
    }

    [Fact]
    public void DescendingCostsNothingExtra()
    {
        Assert.Equal(0f, Bioenergetics.ClimbWatts(100f, -0.5f));
        Assert.True(Bioenergetics.ClimbWatts(100f, 0.5f) > 0f);
    }
}
