using System;
using System.Numerics;

namespace EvoSim.Core.Systems
{
    /// <summary>
    /// Turns intents into velocity and position. Uphill travel slows animals down in
    /// proportion to the gradient along their direction of travel.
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
                var profile = world.Profile(a.Species[i]);

                float speed = intent.Pace <= 1f
                    ? profile.WalkSpeed * intent.Pace
                    : profile.WalkSpeed + (profile.RunSpeed - profile.WalkSpeed) * Math.Min(intent.Pace - 1f, 1f);
                if (intent.Direction == Vector2.Zero) speed = 0f;

                var pos = a.Position[i];
                float grade = Vector2.Dot(terrain.Gradient(pos), intent.Direction);
                if (grade > 0f) speed /= 1f + 3f * grade;

                var velocity = intent.Direction * speed;
                var next = terrain.Clamp(pos + velocity * dt);

                a.Velocity[i] = (next - pos) / dt;
                a.Position[i] = next;
                if (speed > 0f) a.Heading[i] = (float)Math.Atan2(intent.Direction.Y, intent.Direction.X);
            }
        }
    }
}
