using System;
using System.Numerics;
using EvoSim.Core.Brains;
using EvoSim.Core.Genetics;
using EvoSim.Core.Random;

namespace EvoSim.Core.Animals
{
    public enum DeathCause : byte
    {
        None = 0,
        Starvation = 1,
        OldAge = 2,
        Predation = 3,
        Thirst = 4,
        Injury = 5,
    }

    /// <summary>
    /// All animals as parallel arrays (struct-of-arrays). Index i refers to the same
    /// animal in every array until <see cref="Compact"/> removes the dead; stable ids
    /// survive compaction and <see cref="IndexOf"/> finds an animal by id.
    /// </summary>
    public sealed class AnimalStore
    {
        public int Count { get; private set; }

        public int[] Id = new int[0];
        public Species[] Species = new Species[0];
        public Sex[] Sex = new Sex[0];
        public Vector2[] Position = new Vector2[0];
        public Vector2[] Velocity = new Vector2[0];
        public float[] Heading = new float[0];
        public float[] MassKg = new float[0];
        /// <summary>Mass this animal grows to, from its species and its size gene.</summary>
        public float[] AdultMassKg = new float[0];
        public float[] EnergyJoules = new float[0];
        public float[] EnergyCapacity = new float[0];
        public float[] WaterLitres = new float[0];
        public float[] WaterCapacity = new float[0];
        /// <summary>Meat in the stomach waiting to be digested (carnivores).</summary>
        public float[] GutKg = new float[0];
        /// <summary>0 rested, 1 exhausted.</summary>
        public float[] Fatigue = new float[0];
        /// <summary>Age on the life-history clock (see <see cref="SimConfig.LifeHistorySpeedup"/>).</summary>
        public float[] AgeSeconds = new float[0];
        public Genome[] Genome = new Genome[0];
        public int[] Generation = new int[0];
        public int[] MotherId = new int[0];
        /// <summary>Life-history seconds until birth; zero when not pregnant.</summary>
        public float[] GestationLeft = new float[0];
        public Genome[] FatherGenome = new Genome[0];
        /// <summary>Life-history seconds until the animal can breed again.</summary>
        public float[] BreedCooldown = new float[0];
        public Intent[] Intent = new Intent[0];
        public Pcg32[] Rng = new Pcg32[0];
        public DeathCause[] Death = new DeathCause[0];

        int _nextId = 1;
        int[] _indexOfId = new int[16];

        public bool IsAlive(int index) => Death[index] == DeathCause.None;

        public bool IsPregnant(int index) => GestationLeft[index] > 0f;

        /// <summary>Index of the living or just-died animal with this id, or -1.</summary>
        public int IndexOf(int id) => id > 0 && id < _nextId ? _indexOfId[id] : -1;

        public int Add(Species species, Sex sex, Vector2 position, float massKg, float energyJoules, float energyCapacity, float ageSeconds, Pcg32 rng)
        {
            EnsureCapacity(Count + 1);
            int i = Count++;
            int id = _nextId++;
            if (_indexOfId.Length <= id) Array.Resize(ref _indexOfId, Math.Max(id + 1, _indexOfId.Length * 2));
            _indexOfId[id] = i;
            Id[i] = id;
            Species[i] = species;
            Sex[i] = sex;
            Position[i] = position;
            Velocity[i] = Vector2.Zero;
            Heading[i] = 0f;
            MassKg[i] = massKg;
            AdultMassKg[i] = massKg;
            EnergyJoules[i] = energyJoules;
            EnergyCapacity[i] = energyCapacity;
            WaterCapacity[i] = massKg * 0.1f;
            WaterLitres[i] = WaterCapacity[i];
            GutKg[i] = 0f;
            Fatigue[i] = 0f;
            AgeSeconds[i] = ageSeconds;
            Genome[i] = Genetics.Genome.Mean;
            Generation[i] = 0;
            MotherId[i] = 0;
            GestationLeft[i] = 0f;
            FatherGenome[i] = Genetics.Genome.Mean;
            BreedCooldown[i] = 0f;
            Intent[i] = default;
            Rng[i] = rng;
            Death[i] = DeathCause.None;
            return i;
        }

        public void Kill(int index, DeathCause cause)
        {
            if (Death[index] == DeathCause.None) Death[index] = cause;
        }

        public int CountAlive(Species species)
        {
            int n = 0;
            for (int i = 0; i < Count; i++)
                if (Species[i] == species && Death[i] == DeathCause.None) n++;
            return n;
        }

        /// <summary>Removes dead animals while keeping the survivors' relative order.</summary>
        public int Compact()
        {
            int w = 0;
            for (int r = 0; r < Count; r++)
            {
                if (Death[r] != DeathCause.None)
                {
                    _indexOfId[Id[r]] = -1;
                    continue;
                }
                if (w != r) CopyRow(r, w);
                _indexOfId[Id[w]] = w;
                w++;
            }
            int removed = Count - w;
            Count = w;
            return removed;
        }

        void CopyRow(int from, int to)
        {
            Id[to] = Id[from];
            Species[to] = Species[from];
            Sex[to] = Sex[from];
            Position[to] = Position[from];
            Velocity[to] = Velocity[from];
            Heading[to] = Heading[from];
            MassKg[to] = MassKg[from];
            AdultMassKg[to] = AdultMassKg[from];
            EnergyJoules[to] = EnergyJoules[from];
            EnergyCapacity[to] = EnergyCapacity[from];
            WaterLitres[to] = WaterLitres[from];
            WaterCapacity[to] = WaterCapacity[from];
            GutKg[to] = GutKg[from];
            Fatigue[to] = Fatigue[from];
            AgeSeconds[to] = AgeSeconds[from];
            Genome[to] = Genome[from];
            Generation[to] = Generation[from];
            MotherId[to] = MotherId[from];
            GestationLeft[to] = GestationLeft[from];
            FatherGenome[to] = FatherGenome[from];
            BreedCooldown[to] = BreedCooldown[from];
            Intent[to] = Intent[from];
            Rng[to] = Rng[from];
            Death[to] = Death[from];
        }

        void EnsureCapacity(int needed)
        {
            if (Id.Length >= needed) return;
            int size = Math.Max(16, Math.Max(needed, Id.Length * 2));
            Array.Resize(ref Id, size);
            Array.Resize(ref Species, size);
            Array.Resize(ref Sex, size);
            Array.Resize(ref Position, size);
            Array.Resize(ref Velocity, size);
            Array.Resize(ref Heading, size);
            Array.Resize(ref MassKg, size);
            Array.Resize(ref AdultMassKg, size);
            Array.Resize(ref EnergyJoules, size);
            Array.Resize(ref EnergyCapacity, size);
            Array.Resize(ref WaterLitres, size);
            Array.Resize(ref WaterCapacity, size);
            Array.Resize(ref GutKg, size);
            Array.Resize(ref Fatigue, size);
            Array.Resize(ref AgeSeconds, size);
            Array.Resize(ref Genome, size);
            Array.Resize(ref Generation, size);
            Array.Resize(ref MotherId, size);
            Array.Resize(ref GestationLeft, size);
            Array.Resize(ref FatherGenome, size);
            Array.Resize(ref BreedCooldown, size);
            Array.Resize(ref Intent, size);
            Array.Resize(ref Rng, size);
            Array.Resize(ref Death, size);
        }
    }
}
