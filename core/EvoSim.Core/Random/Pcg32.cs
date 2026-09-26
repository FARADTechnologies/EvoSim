using System;

namespace EvoSim.Core.Random
{
    /// <summary>
    /// PCG-XSH-RR 64/32 generator (O'Neill, 2014). Used instead of System.Random so a
    /// seed produces the same sequence under .NET, Mono and IL2CPP.
    /// </summary>
    public struct Pcg32
    {
        const ulong Multiplier = 6364136223846793005UL;

        ulong _state;
        readonly ulong _increment;

        public Pcg32(ulong seed, ulong stream = 54UL)
        {
            _state = 0UL;
            _increment = (stream << 1) | 1UL;
            NextUInt();
            _state += seed;
            NextUInt();
        }

        public uint NextUInt()
        {
            ulong old = _state;
            _state = unchecked(old * Multiplier + _increment);
            uint xorShifted = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
        }

        /// <summary>Uniform float in [0, 1).</summary>
        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

        /// <summary>Uniform float in [min, max).</summary>
        public float Range(float min, float max) => min + (max - min) * NextFloat();

        /// <summary>Uniform int in [0, maxExclusive) without modulo bias.</summary>
        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 0) throw new ArgumentOutOfRangeException(nameof(maxExclusive));
            uint bound = (uint)maxExclusive;
            uint threshold = (uint)(-(int)bound) % bound;
            while (true)
            {
                uint r = NextUInt();
                if (r >= threshold) return (int)(r % bound);
            }
        }

        public bool Chance(float probability) => NextFloat() < probability;

        /// <summary>Standard normal sample (Box–Muller).</summary>
        public float NextGaussian()
        {
            float u1 = 1f - NextFloat();
            float u2 = NextFloat();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }

        /// <summary>Derives an independent generator, e.g. one per animal.</summary>
        public Pcg32 Fork(ulong stream) => new Pcg32(((ulong)NextUInt() << 32) | NextUInt(), stream);
    }
}
