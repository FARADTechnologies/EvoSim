using System;
using EvoSim.Core.Animals;
using EvoSim.Core.Brains;
using EvoSim.Core.Energy;

namespace EvoSim.Core.Systems
{
    /// <summary>
    /// Burns stored energy and water and tracks tiredness. Basal metabolism scales with
    /// mass^0.75 and with the extra tissue speed and senses need; locomotion and climbing
    /// cost what they cost a mammal of that mass; water loss rises with the metabolic rate.
    /// Carnivores digest the meat in their stomach into reserves. Animals die of
    /// starvation or thirst when the reserve runs out.
    /// </summary>
    public sealed class MetabolismSystem : ISimSystem
    {
        /// <summary>Hours of walking or grazing that build up full fatigue.</summary>
        public const float ActiveHoursToTired = 16f;
        /// <summary>Hours of rest that clear full fatigue.</summary>
        public const float RestHoursToRecover = 3f;
        /// <summary>Hours a full wolf stomach takes to digest.</summary>
        public const float DigestionHours = 12f;

        public void Step(World world, float dt)
        {
            var a = world.Animals;
            var terrain = world.Terrain;
            for (int i = 0; i < a.Count; i++)
            {
                if (!a.IsAlive(i)) continue;
                var p = world.Profile(a.Species[i]);
                float mass = a.MassKg[i];
                var v = a.Velocity[i];
                float speed = v.Length();
                float climb = System.Numerics.Vector2.Dot(terrain.Gradient(a.Position[i]), v);

                float basal = Bioenergetics.BasalWatts(mass) * a.Genome[i].BasalFactor;
                float watts = basal + Bioenergetics.LocomotionWatts(mass, speed) + Bioenergetics.ClimbWatts(mass, climb);
                a.EnergyJoules[i] -= watts * dt;

                // Digest: the stomach empties into the reserves over about half a day.
                if (a.GutKg[i] > 0f)
                {
                    float digest = Math.Min(a.GutKg[i], p.GutFraction * mass / (DigestionHours * 3600f) * dt);
                    a.GutKg[i] -= digest;
                    a.EnergyJoules[i] = Math.Min(a.EnergyCapacity[i], a.EnergyJoules[i] + digest * Bioenergetics.MeatJoulesPerKg);
                }

                float exertion = (float)Math.Sqrt(watts / Math.Max(basal, 1f));
                a.WaterLitres[i] -= Bioenergetics.WaterLossLitresPerDay(mass) * exertion / 86400f * dt;

                // Running drains endurance; walking and grazing tire slowly; rest recovers.
                float walk = p.WalkSpeed;
                float fatigue = a.Fatigue[i];
                if (speed > 1.5f * walk)
                    fatigue += dt * (speed - 1.5f * walk) / Math.Max(p.RunSpeed - 1.5f * walk, 1f) / p.EnduranceSeconds;
                if (a.Intent[i].Activity == Activity.Rest)
                    fatigue -= dt / (RestHoursToRecover * 3600f);
                else
                    fatigue += dt / (ActiveHoursToTired * 3600f);
                if (speed < 0.3f * walk) fatigue -= dt / (8f * RestHoursToRecover * 3600f);  // standing eases it a little
                a.Fatigue[i] = Math.Clamp(fatigue, 0f, 1f);

                if (a.EnergyJoules[i] <= 0f)
                {
                    a.EnergyJoules[i] = 0f;
                    world.Die(i, DeathCause.Starvation);
                }
                else if (a.WaterLitres[i] <= 0f)
                {
                    a.WaterLitres[i] = 0f;
                    world.Die(i, DeathCause.Thirst);
                }
            }
        }
    }
}
