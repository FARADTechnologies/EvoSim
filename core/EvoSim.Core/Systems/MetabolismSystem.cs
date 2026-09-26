using EvoSim.Core.Animals;
using EvoSim.Core.Energy;

namespace EvoSim.Core.Systems
{
    /// <summary>
    /// Burns stored energy: basal metabolism, locomotion and climbing, all scaled by body
    /// mass. Animals whose reserves run out die of starvation.
    /// </summary>
    public sealed class MetabolismSystem : ISimSystem
    {
        public void Step(World world, float dt)
        {
            var a = world.Animals;
            var terrain = world.Terrain;
            for (int i = 0; i < a.Count; i++)
            {
                if (!a.IsAlive(i)) continue;
                float mass = a.MassKg[i];
                var v = a.Velocity[i];
                float speed = v.Length();
                float climb = System.Numerics.Vector2.Dot(terrain.Gradient(a.Position[i]), v);

                float watts = Bioenergetics.BasalWatts(mass)
                              + Bioenergetics.LocomotionWatts(mass, speed)
                              + Bioenergetics.ClimbWatts(mass, climb);

                a.EnergyJoules[i] -= watts * dt;
                if (a.EnergyJoules[i] <= 0f)
                {
                    a.EnergyJoules[i] = 0f;
                    a.Kill(i, DeathCause.Starvation);
                }
            }
        }
    }
}
