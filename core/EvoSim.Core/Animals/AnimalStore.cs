using System;
using System.Numerics;
using EvoSim.Core.Brains;
using EvoSim.Core.Random;

namespace EvoSim.Core.Animals
{
    public enum DeathCause : byte
    {
        None = 0,
        Starvation = 1,
        OldAge = 2,
        Predation = 3,
    }

    /// <summary>
    /// All animals as parallel arrays (struct-of-arrays). Index i refers to the same
    /// animal in every array until <see cref="Compact"/> removes the dead; stable ids
    /// survive compaction.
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
        public float[] EnergyJoules = new float[0];
        public float[] EnergyCapacity = new float[0];
        public float[] AgeSeconds = new float[0];
        public Intent[] Intent = new Intent[0];
        public Pcg32[] Rng = new Pcg32[0];
        public DeathCause[] Death = new DeathCause[0];

        int _nextId = 1;

        public bool IsAlive(int index) => Death[index] == DeathCause.None;

        public int Add(Species species, Sex sex, Vector2 position, float massKg, float energyJoules, float energyCapacity, float ageSeconds, Pcg32 rng)
        {
            EnsureCapacity(Count + 1);
            int i = Count++;
            Id[i] = _nextId++;
            Species[i] = species;
            Sex[i] = sex;
            Position[i] = position;
            Velocity[i] = Vector2.Zero;
            Heading[i] = 0f;
            MassKg[i] = massKg;
            EnergyJoules[i] = energyJoules;
            EnergyCapacity[i] = energyCapacity;
            AgeSeconds[i] = ageSeconds;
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
                if (Death[r] != DeathCause.None) continue;
                if (w != r) CopyRow(r, w);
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
            EnergyJoules[to] = EnergyJoules[from];
            EnergyCapacity[to] = EnergyCapacity[from];
            AgeSeconds[to] = AgeSeconds[from];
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
            Array.Resize(ref EnergyJoules, size);
            Array.Resize(ref EnergyCapacity, size);
            Array.Resize(ref AgeSeconds, size);
            Array.Resize(ref Intent, size);
            Array.Resize(ref Rng, size);
            Array.Resize(ref Death, size);
        }
    }
}
