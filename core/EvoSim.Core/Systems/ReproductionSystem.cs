using System;
using System.Collections.Generic;
using System.Numerics;
using EvoSim.Core.Animals;
using EvoSim.Core.Brains;
using EvoSim.Core.Energy;
using EvoSim.Core.Genetics;

namespace EvoSim.Core.Systems
{
    /// <summary>
    /// Mating, gestation, birth and growth on the life-history clock.
    ///
    /// A female seeking a mate conceives when a ready male of her species is within a few
    /// metres and their genomes are close enough. After the species' gestation she gives
    /// birth to a litter whose size follows her fertility gene; each young inherits a
    /// crossover of both parents' genes with mutation. The mother pays for her young: their
    /// starting reserves in full, and the tissue of their bodies at 1/LifeHistorySpeedup of
    /// its real cost (see <see cref="SimConfig.LifeHistorySpeedup"/>). Young animals grow
    /// towards their adult mass, paying for each kilogram of tissue the same way. Until
    /// weaned they nurse: a mother close by passes on energy and water from her own reserves.
    /// </summary>
    public sealed class ReproductionSystem : ISimSystem
    {
        public const float MatingMeters = 4f;
        /// <summary>Life-history days a male needs between matings.</summary>
        public const float MaleRecoveryDays = 2f;
        /// <summary>Share of its reserve capacity a newborn starts with, for an average-fertility mother.</summary>
        public const float NewbornReserve = 0.6f;
        /// <summary>Share of the time to maturity during which the young depend on their mother.</summary>
        public const float WeaningShare = 0.5f;
        /// <summary>How close the young must be to nurse.</summary>
        public const float NursingMeters = 30f;
        /// <summary>Reserve level the mother tops her young up to, and the level below which she stops giving.</summary>
        public const float NursedLevel = 0.7f, MotherFloor = 0.3f;
        /// <summary>Share of what the mother gives that reaches the young as stored energy.</summary>
        public const float NursingEfficiency = 0.75f;
        /// <summary>Hours a mother needs to fill an empty young to that level.</summary>
        public const float NursingHours = 2f;

        readonly List<int> _nearby = new List<int>();

        public void Step(World world, float dt)
        {
            var a = world.Animals;
            float speedup = world.Config.LifeHistorySpeedup;
            float lifeDt = dt * speedup;
            int count = a.Count;  // young born this tick start next tick
            for (int i = 0; i < count; i++)
            {
                if (!a.IsAlive(i)) continue;
                if (a.BreedCooldown[i] > 0f) a.BreedCooldown[i] = Math.Max(0f, a.BreedCooldown[i] - lifeDt);
                Grow(world, i, speedup);
                Nurse(world, i, dt);

                if (a.IsPregnant(i))
                {
                    a.GestationLeft[i] -= lifeDt;
                    if (a.GestationLeft[i] <= 0f) GiveBirth(world, i);
                }
                else if (a.Sex[i] == Sex.Female && a.Intent[i].Activity == Activity.Mate && world.ReadyToBreed(i))
                {
                    TryConceive(world, i);
                }
            }
        }

        void TryConceive(World world, int female)
        {
            var a = world.Animals;
            _nearby.Clear();
            world.Grid.Query(a.Position[female], MatingMeters, _nearby);
            foreach (int m in _nearby)
            {
                if (m == female || !a.IsAlive(m) || a.Species[m] != a.Species[female] || a.Sex[m] != Sex.Male) continue;
                if (!world.ReadyToBreed(m)) continue;
                if (Genome.Distance(a.Genome[female], a.Genome[m]) > world.Config.MaxMatingDistance) continue;

                var p = world.Profile(a.Species[female]);
                a.GestationLeft[female] = p.GestationDays * 86400f;
                a.FatherGenome[female] = a.Genome[m];
                a.BreedCooldown[m] = MaleRecoveryDays * 86400f;
                a.Intent[female] = default;  // decide afresh next tick
                a.Intent[m] = default;
                world.Conceptions++;
                return;
            }
        }

        void GiveBirth(World world, int mother)
        {
            var a = world.Animals;
            var p = world.Profile(a.Species[mother]);
            float speedup = world.Config.LifeHistorySpeedup;
            ref var rng = ref a.Rng[mother];
            a.GestationLeft[mother] = 0f;
            a.BreedCooldown[mother] = Math.Max(0f, (p.BreedingIntervalDays - p.GestationDays) * 86400f);

            var mg = a.Genome[mother];
            float mean = p.LitterSize * mg.Fertility;
            int litter = Math.Max(1, (int)mean + (rng.Chance(mean - (int)mean) ? 1 : 0));
            float startShare = NewbornReserve / (float)Math.Sqrt(mg.Fertility);
            var motherPos = a.Position[mother];
            float heading = a.Heading[mother];
            int motherId = a.Id[mother];
            int generation = a.Generation[mother] + 1;
            var fatherGenome = a.FatherGenome[mother];

            for (int k = 0; k < litter; k++)
            {
                var g = Genome.Inherit(a.Genome[mother], fatherGenome, ref a.Rng[mother], world.Config.MutationSigma);
                var sex = a.Rng[mother].Chance(0.5f) ? Sex.Male : Sex.Female;
                float mass = p.BirthMassKg * g.Size;
                float capacity = Bioenergetics.ReserveCapacityJoules(mass, p.FatFraction);
                float reserves = capacity * startShare;
                float cost = reserves + mass * Bioenergetics.TissueJoulesPerKg / speedup;
                // A mother never spends herself below a tenth of her capacity on a litter.
                if (a.EnergyJoules[mother] - cost < 0.1f * a.EnergyCapacity[mother]) break;
                a.EnergyJoules[mother] -= cost;

                var offset = new Vector2(a.Rng[mother].Range(-1f, 1f), a.Rng[mother].Range(-1f, 1f));
                var childRng = a.Rng[mother].Fork((ulong)world.Animals.Count + 7919UL);
                int c = world.AddAnimal(a.Species[mother], sex, world.Terrain.Clamp(motherPos + offset), g, mass, reserves, 0f, childRng);
                a.MotherId[c] = motherId;
                a.Generation[c] = generation;
                a.Heading[c] = heading;
                world.Births[(int)a.Species[c]]++;
            }
        }

        /// <summary>
        /// A dependent young animal near its living mother draws energy and water from her.
        /// The transfer is real: she loses more than the young gains, so a big litter is a
        /// real cost, and she stops giving when she falls low herself.
        /// </summary>
        static void Nurse(World world, int i, float dt)
        {
            var a = world.Animals;
            if (a.MotherId[i] == 0) return;
            var p = world.Profile(a.Species[i]);
            if (a.AgeSeconds[i] >= WeaningShare * p.MaturityYears * AgingSystem.SecondsPerYear) return;
            int m = a.IndexOf(a.MotherId[i]);
            if (m < 0 || !a.IsAlive(m)) return;
            if (Vector2.DistanceSquared(a.Position[i], a.Position[m]) > NursingMeters * NursingMeters) return;

            float perSecond = 1f / (NursingHours * 3600f);
            float energyWanted = NursedLevel * a.EnergyCapacity[i] - a.EnergyJoules[i];
            float energySpare = a.EnergyJoules[m] - MotherFloor * a.EnergyCapacity[m];
            if (energyWanted > 0f && energySpare > 0f)
            {
                float gained = Math.Min(energyWanted, a.EnergyCapacity[i] * perSecond * dt);
                float given = Math.Min(gained / NursingEfficiency, energySpare);
                a.EnergyJoules[m] -= given;
                a.EnergyJoules[i] += given * NursingEfficiency;
            }
            float waterWanted = NursedLevel * a.WaterCapacity[i] - a.WaterLitres[i];
            float waterSpare = a.WaterLitres[m] - MotherFloor * a.WaterCapacity[m];
            if (waterWanted > 0f && waterSpare > 0f)
            {
                float taken = Math.Min(Math.Min(waterWanted, a.WaterCapacity[i] * perSecond * dt), waterSpare);
                a.WaterLitres[m] -= taken;
                a.WaterLitres[i] += taken;
            }
        }

        /// <summary>
        /// Young animals grow along 1 − e^(−3·age/maturity) towards adult mass (95 % at
        /// maturity), when they have the reserves to pay for it.
        /// </summary>
        static void Grow(World world, int i, float speedup)
        {
            var a = world.Animals;
            if (a.MassKg[i] >= a.AdultMassKg[i]) return;
            var p = world.Profile(a.Species[i]);
            float birth = p.BirthMassKg * a.Genome[i].Size;
            float t = a.AgeSeconds[i] / (p.MaturityYears * AgingSystem.SecondsPerYear);
            float target = Math.Min(a.AdultMassKg[i], birth + (a.AdultMassKg[i] - birth) * (1f - (float)Math.Exp(-3f * t)));
            float gain = target - a.MassKg[i];
            if (gain <= 0f) return;
            float cost = gain * Bioenergetics.TissueJoulesPerKg / speedup;
            if (a.EnergyJoules[i] - cost < 0.25f * a.EnergyCapacity[i]) return;  // too hungry to grow
            a.EnergyJoules[i] -= cost;
            a.MassKg[i] = target;
            a.EnergyCapacity[i] = Bioenergetics.ReserveCapacityJoules(target, p.FatFraction);
            a.WaterCapacity[i] = target * p.WaterReservePerKg;
        }
    }
}
