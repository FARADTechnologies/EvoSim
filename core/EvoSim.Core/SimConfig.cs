namespace EvoSim.Core
{
    public sealed class SimConfig
    {
        /// <summary>Seed for every random decision in a run.</summary>
        public ulong Seed = 1;

        /// <summary>Simulated seconds per tick. 0.05 s = 20 ticks per simulated second.</summary>
        public float TickSeconds = 0.05f;

        /// <summary>Cell size of the neighbour grid in metres; about the largest sense radius works well.</summary>
        public float GridCellMeters = 100f;

        public int InitialElk = 60;
        public int InitialWolves = 6;

        /// <summary>Founding elk are placed in herds of this size (northern range cow herds run to dozens).</summary>
        public int ElkHerdSize = 15;

        /// <summary>Founding wolves are placed in packs of this size (Yellowstone packs average about ten).</summary>
        public int WolfPackSize = 6;

        /// <summary>
        /// Relative regrowth rate of grazed forage, per day (logistic r). Grazed grassland
        /// swards regrow a few per cent a day in the growing season.
        /// </summary>
        public float ForageRegrowthPerDay = 0.05f;

        /// <summary>Forage capacity used when no forage map is supplied, g/m² of dry matter.</summary>
        public float DefaultForageGramsPerSquareMetre = 150f;

        /// <summary>
        /// How much faster life history runs than behaviour: ageing, maturity, gestation and
        /// breeding intervals pass this many times faster, while movement, feeding, drinking
        /// and metabolism keep their real rates. At 30 an elk matures in about 24 simulated
        /// days and a run of a few simulated months spans several generations. Building new
        /// tissue (growth, offspring) costs 1/LifeHistorySpeedup of its real energy, so the
        /// share of the budget spent on reproduction stays realistic. 1 is fully realistic.
        /// </summary>
        public float LifeHistorySpeedup = 30f;

        /// <summary>Spread of each gene in the founding population (log-normal sigma).</summary>
        public float FoundingGeneSigma = 0.1f;

        /// <summary>Mutation size per gene per generation (log-normal sigma).</summary>
        public float MutationSigma = 0.05f;

        /// <summary>
        /// Largest genetic distance (see <see cref="Genetics.Genome.Distance"/>) at which two
        /// animals still mate; populations that drift further apart stop interbreeding.
        /// </summary>
        public float MaxMatingDistance = 1.0f;

        /// <summary>Seconds between full decisions of a brain; steering in between runs every tick.</summary>
        public float DecisionSeconds = 1f;
    }
}
