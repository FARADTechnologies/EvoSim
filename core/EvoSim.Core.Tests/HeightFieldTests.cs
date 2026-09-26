using System.Numerics;
using EvoSim.Core.Environment;

namespace EvoSim.Core.Tests;

public class HeightFieldTests
{
    // 3 x 3 grid over 100 m, row 0 = north edge:
    //   north  0  10  20
    //          0  10  20
    //   south  0  10  20
    static HeightField EastRamp() =>
        new(new float[] { 0, 10, 20, 0, 10, 20, 0, 10, 20 }, 3, 100f);

    [Fact]
    public void SamplesGridPointsExactly()
    {
        var hf = EastRamp();
        Assert.Equal(0f, hf.HeightAt(new Vector2(0, 0)), 4);
        Assert.Equal(10f, hf.HeightAt(new Vector2(50, 100)), 4);
        Assert.Equal(20f, hf.HeightAt(new Vector2(100, 50)), 4);
    }

    [Fact]
    public void InterpolatesBetweenPoints()
    {
        Assert.Equal(5f, EastRamp().HeightAt(new Vector2(25, 70)), 4);
    }

    [Fact]
    public void GradientPointsUphill()
    {
        var g = EastRamp().Gradient(new Vector2(50, 50));
        Assert.Equal(0.2f, g.X, 4);
        Assert.Equal(0f, g.Y, 4);
        Assert.Equal(11.31f, EastRamp().SlopeDegrees(new Vector2(50, 50)), 2);
    }

    [Fact]
    public void ReadsSixteenBitRaw()
    {
        // two samples per row, little-endian: 0, 65535 / 65535, 0
        byte[] raw = { 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00 };
        var hf = HeightField.FromR16(raw, 2, 10f, 1000f, 2000f);
        Assert.Equal(1000f, hf.MinHeight, 3);
        Assert.Equal(2000f, hf.MaxHeight, 3);
        Assert.Equal(2000f, hf.HeightAt(new Vector2(10, 10)), 3); // north-east
        Assert.Equal(2000f, hf.HeightAt(new Vector2(0, 0)), 3);   // south-west
    }
}
