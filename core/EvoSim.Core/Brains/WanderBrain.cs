using System;
using System.Numerics;

namespace EvoSim.Core.Brains
{
    /// <summary>
    /// Placeholder brain: a correlated random walk that avoids slopes the species cannot
    /// climb, with pauses in which grazers graze and others rest. The needs-based brain
    /// (issue #10) replaces it.
    /// </summary>
    public sealed class WanderBrain : IBrain
    {
        public float TurnStdRadians = 0.35f;
        public float RestChance = 0.01f;

        public void Think(World world, int index, ref Intent intent)
        {
            var animals = world.Animals;
            ref var rng = ref animals.Rng[index];

            if (intent.Activity == Activity.Rest || intent.Activity == Activity.Graze)
            {
                if (rng.Chance(0.02f)) intent.Activity = Activity.Walk;
                return;
            }
            if (rng.Chance(RestChance))
            {
                bool grazer = world.Profile(animals.Species[index]).DailyIntakeFraction > 0f;
                intent = new Intent { Activity = grazer ? Activity.Graze : Activity.Rest };
                return;
            }

            float heading = animals.Heading[index] + rng.NextGaussian() * TurnStdRadians;
            var dir = new Vector2((float)Math.Cos(heading), (float)Math.Sin(heading));

            var profile = world.Profile(animals.Species[index]);
            var ahead = world.Terrain.Clamp(animals.Position[index] + dir * 5f);
            if (world.Terrain.SlopeDegrees(ahead) > profile.MaxSlopeDegrees || !world.Terrain.Contains(animals.Position[index] + dir * 5f))
                dir = -dir;

            intent.Direction = dir;
            intent.Pace = 1f;
            intent.Activity = Activity.Walk;
        }
    }
}
