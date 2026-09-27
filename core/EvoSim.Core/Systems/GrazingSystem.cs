using System;
using EvoSim.Core.Brains;
using EvoSim.Core.Energy;

namespace EvoSim.Core.Systems
{
    /// <summary>
    /// Grazers whose intent is <see cref="Activity.Graze"/> eat forage from the cell they
    /// stand in and store its energy, until their reserves are full. Intake follows body
    /// mass: the species' daily dry-matter intake spread over its daily grazing time.
    /// </summary>
    public sealed class GrazingSystem : ISimSystem
    {
        /// <summary>Elk spend roughly ten hours a day feeding.</summary>
        public const float GrazingSecondsPerDay = 10f * 3600f;

        public void Step(World world, float dt)
        {
            var a = world.Animals;
            var forage = world.Forage;
            for (int i = 0; i < a.Count; i++)
            {
                if (!a.IsAlive(i) || a.Intent[i].Activity != Activity.Graze) continue;
                var profile = world.Profile(a.Species[i]);
                if (profile.DailyIntakeFraction <= 0f) continue;
                float room = a.EnergyCapacity[i] - a.EnergyJoules[i];
                if (room <= 0f) continue;

                float wantedGrams = profile.DailyIntakeFraction * a.MassKg[i] * 1000f / GrazingSecondsPerDay * dt;
                wantedGrams = Math.Min(wantedGrams, room / Bioenergetics.ForageJoulesPerGram);
                float eaten = forage.Graze(a.Position[i], wantedGrams);
                a.EnergyJoules[i] += eaten * Bioenergetics.ForageJoulesPerGram;
            }
        }
    }
}
