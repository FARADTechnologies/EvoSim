using System;
using EvoSim.Core.Random;

namespace EvoSim.Core.Genetics
{
    /// <summary>
    /// Heritable traits as multipliers on the species' values, 1 being the species mean.
    /// Every trait has a cost somewhere in the energy budget or the life history, so
    /// selection has something to trade off rather than pushing each gene to its limit.
    /// </summary>
    public struct Genome
    {
        public const int GeneCount = 6;
        public const float MinValue = 0.5f;
        public const float MaxValue = 2f;

        /// <summary>Adult body mass. Bigger animals store more and win fights but pay basal metabolism on more mass and run slightly slower.</summary>
        public float Size;

        /// <summary>Running speed. Costs basal metabolism (muscle upkeep).</summary>
        public float Speed;

        /// <summary>Sense radius. Costs basal metabolism (sensory and nervous tissue).</summary>
        public float Sense;

        /// <summary>Boldness: grazers flee wolves later, predators start hunting when less hungry and take on stronger prey.</summary>
        public float Boldness;

        /// <summary>Fertility: litter size and the share of reserves a mother puts into each offspring's start.</summary>
        public float Fertility;

        /// <summary>Sociability: how strongly an animal keeps to its herd or pack.</summary>
        public float Sociability;

        public static Genome Mean => new Genome { Size = 1f, Speed = 1f, Sense = 1f, Boldness = 1f, Fertility = 1f, Sociability = 1f };

        public float this[int gene]
        {
            get
            {
                switch (gene)
                {
                    case 0: return Size;
                    case 1: return Speed;
                    case 2: return Sense;
                    case 3: return Boldness;
                    case 4: return Fertility;
                    case 5: return Sociability;
                    default: throw new ArgumentOutOfRangeException(nameof(gene));
                }
            }
            set
            {
                float v = Math.Clamp(value, MinValue, MaxValue);
                switch (gene)
                {
                    case 0: Size = v; break;
                    case 1: Speed = v; break;
                    case 2: Sense = v; break;
                    case 3: Boldness = v; break;
                    case 4: Fertility = v; break;
                    case 5: Sociability = v; break;
                    default: throw new ArgumentOutOfRangeException(nameof(gene));
                }
            }
        }

        public static string Name(int gene) => Names[gene];

        static readonly string[] Names = { "size", "speed", "sense", "boldness", "fertility", "sociability" };

        /// <summary>Standing variation of a founding population: each gene log-normal around 1.</summary>
        public static Genome Random(ref Pcg32 rng, float sigma)
        {
            var g = Mean;
            for (int k = 0; k < GeneCount; k++) g[k] = (float)Math.Exp(rng.NextGaussian() * sigma);
            return g;
        }

        /// <summary>
        /// Offspring genome: each gene comes from either parent (uniform crossover), then
        /// mutates by a log-normal factor, so mutation is symmetric on a ratio scale.
        /// </summary>
        public static Genome Inherit(in Genome mother, in Genome father, ref Pcg32 rng, float mutationSigma)
        {
            var child = Mean;
            for (int k = 0; k < GeneCount; k++)
            {
                float v = rng.Chance(0.5f) ? mother[k] : father[k];
                child[k] = v * (float)Math.Exp(rng.NextGaussian() * mutationSigma);
            }
            return child;
        }

        /// <summary>Euclidean distance between genomes on a log scale; 0 for identical genomes.</summary>
        public static float Distance(in Genome a, in Genome b)
        {
            double sum = 0;
            for (int k = 0; k < GeneCount; k++)
            {
                double d = Math.Log(a[k]) - Math.Log(b[k]);
                sum += d * d;
            }
            return (float)Math.Sqrt(sum);
        }

        /// <summary>
        /// Multiplier on basal metabolism for the extra tissue speed and senses need:
        /// 0.4 per unit of speed and 0.2 per unit of sense above the species mean.
        /// </summary>
        public float BasalFactor => Math.Max(0.5f, 1f + 0.4f * (Speed - 1f) + 0.2f * (Sense - 1f));
    }
}
