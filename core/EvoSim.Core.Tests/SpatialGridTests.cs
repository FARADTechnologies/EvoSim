using System.Numerics;
using EvoSim.Core.Random;
using EvoSim.Core.Spatial;

namespace EvoSim.Core.Tests;

public class SpatialGridTests
{
    [Fact]
    public void QueryMatchesBruteForce()
    {
        var rng = new Pcg32(5);
        var points = new Vector2[2000];
        for (int i = 0; i < points.Length; i++) points[i] = new Vector2(rng.Range(0, 1000), rng.Range(0, 1000));

        var grid = new SpatialGrid(1000f, 50f);
        grid.Build(points, points.Length);

        var found = new List<int>();
        for (int q = 0; q < 50; q++)
        {
            var center = new Vector2(rng.Range(0, 1000), rng.Range(0, 1000));
            float radius = rng.Range(5, 150);
            found.Clear();
            grid.Query(center, radius, found);

            var expected = Enumerable.Range(0, points.Length)
                .Where(i => Vector2.DistanceSquared(points[i], center) <= radius * radius)
                .OrderBy(i => i);
            Assert.Equal(expected, found.OrderBy(i => i));
        }
    }
}
