using System;
using System.Numerics;

namespace EvoSim.Core.Systems
{
    /// <summary>
    /// Turns intents into velocity and position. Top speed follows the speed gene and body
    /// size, and drops for young, starving and exhausted animals; uphill travel slows
    /// animals in proportion to the gradient along their direction of travel.
    /// </summary>
    public sealed class MovementSystem : ISimSystem
    {
        public void Step(World world, float dt)
        {
            var a = world.Animals;
            var terrain = world.Terrain;
            for (int i = 0; i < a.Count; i++)
            {
                if (!a.IsAlive(i)) continue;
                var intent = a.Intent[i];
                var pos = a.Position[i];
                if (intent.Direction == Vector2.Zero || intent.Pace <= 0f)
                {
                    a.Velocity[i] = Vector2.Zero;
                    continue;
                }

                float pace = intent.Pace;
                if (a.Fatigue[i] > 0.9f) pace = Math.Min(pace, 1f);  // exhausted: no more running
                float speed = pace <= 1f
                    ? WalkSpeed(world, i) * pace
                    : WalkSpeed(world, i) + (RunSpeed(world, i) - WalkSpeed(world, i)) * Math.Min(pace - 1f, 1f);

                float grade = Vector2.Dot(terrain.Gradient(pos), intent.Direction);
                if (grade > 0f) speed /= 1f + 3f * grade;

                var next = terrain.Clamp(pos + intent.Direction * speed * dt);
                a.Velocity[i] = (next - pos) / dt;
                a.Position[i] = next;
                a.Heading[i] = (float)Math.Atan2(intent.Direction.Y, intent.Direction.X);
            }
        }

        public static float WalkSpeed(World world, int i) => world.Profile(world.Animals.Species[i]).WalkSpeed;

        /// <summary>
        /// Full running speed: the species' speed times the speed gene, slightly lower for
        /// bigger animals (mass^-0.1), lower for the young (square root of the share of adult
        /// mass reached) and for animals in poor condition (down to 60 % when starving).
        /// </summary>
        public static float RunSpeed(World world, int i)
        {
            var a = world.Animals;
            var p = world.Profile(a.Species[i]);
            float grown = (float)Math.Sqrt(Math.Clamp(a.MassKg[i] / Math.Max(a.AdultMassKg[i], 1f), 0.25f, 1f));
            float condition = 0.6f + 0.4f * Math.Clamp(a.EnergyJoules[i] / Math.Max(a.EnergyCapacity[i], 1f) * 2f, 0f, 1f);
            float size = (float)Math.Pow(a.Genome[i].Size, -0.1);
            return p.RunSpeed * a.Genome[i].Speed * size * grown * condition;
        }
    }
}
