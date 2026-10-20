using System.Numerics;
using EvoSim.Core.Environment;

namespace EvoSim.Core.Tests;

public class WaterFieldTests
{
    [Fact]
    public void RawRowZeroIsTheNorthEdge()
    {
        // 2x2 cells over 100 m in 0.25 m units: north row 0 and 4 m, south row 8 and 12 m.
        byte[] raw = { 0, 0, 16, 0, 32, 0, 48, 0 };
        var field = WaterField.FromR16(raw, 2, 100f, 0.25f);
        Assert.Equal(0f, field.DistanceAt(new Vector2(25, 75)), 3);
        Assert.Equal(12f, field.DistanceAt(new Vector2(75, 25)), 3);
    }

    [Fact]
    public void DirectionLeadsToTheLake()
    {
        var lake = WaterField.Lake(1000f, new Vector2(500, 500), 50f);
        var start = new Vector2(800, 300);
        Assert.False(lake.CanDrink(start, 2f));
        var p = start;
        for (int step = 0; step < 400 && !lake.CanDrink(p, 2f); step++)
            p += lake.DirectionToWater(p) * 2f;
        Assert.True(lake.CanDrink(p, 3f));
        Assert.True(Vector2.Distance(p, new Vector2(500, 500)) < 56f);
    }

    [Fact]
    public void EverywhereMeansAlwaysDrinkable()
    {
        var water = WaterField.Everywhere(5000f);
        Assert.True(water.CanDrink(new Vector2(1234, 4321), 0.5f));
        Assert.Equal(Vector2.Zero, water.DirectionToWater(new Vector2(10, 10)));
    }
}
