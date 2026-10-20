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

        /// <summary>
        /// Relative regrowth rate of grazed forage, per day (logistic r). Grazed grassland
        /// swards regrow a few per cent a day in the growing season.
        /// </summary>
        public float ForageRegrowthPerDay = 0.05f;

        /// <summary>Forage capacity used when no forage map is supplied, g/m² of dry matter.</summary>
        public float DefaultForageGramsPerSquareMetre = 150f;
    }
}
