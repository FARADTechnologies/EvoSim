namespace EvoSim.Core.Animals
{
    public enum Species : byte
    {
        Elk = 0,
        Wolf = 1,
    }

    public enum Sex : byte
    {
        Female = 0,
        Male = 1,
    }

    /// <summary>Species-level defaults. Individual variation comes from the genome (see issue #11).</summary>
    public sealed class SpeciesProfile
    {
        public Species Species;
        public string Name;
        public float AdultMassKg;
        public float WalkSpeed;
        public float RunSpeed;
        public float SenseRadius;
        public float FatFraction;
        public float MaxSlopeDegrees;
        public float LifespanYears;

        /// <summary>Forage dry matter eaten per day as a share of body mass; zero for non-grazers.</summary>
        public float DailyIntakeFraction;

        /// <summary>
        /// Yellowstone elk: cows about 225 kg and bulls about 320 kg; walk 1.3 m/s,
        /// sustained run about 13 m/s; eat about 2.5 % of body mass in dry matter a day.
        /// </summary>
        public static readonly SpeciesProfile Elk = new SpeciesProfile
        {
            Species = Species.Elk,
            Name = "Elk",
            AdultMassKg = 250f,
            WalkSpeed = 1.3f,
            RunSpeed = 13f,
            SenseRadius = 250f,
            FatFraction = 0.12f,
            MaxSlopeDegrees = 40f,
            LifespanYears = 15f,
            DailyIntakeFraction = 0.025f,
        };

        /// <summary>
        /// Yellowstone gray wolves average 45–50 kg; travel at a trot of about 2.5 m/s,
        /// chase at about 14 m/s.
        /// </summary>
        public static readonly SpeciesProfile Wolf = new SpeciesProfile
        {
            Species = Species.Wolf,
            Name = "Wolf",
            AdultMassKg = 47f,
            WalkSpeed = 2.5f,
            RunSpeed = 14f,
            SenseRadius = 400f,
            FatFraction = 0.10f,
            MaxSlopeDegrees = 45f,
            LifespanYears = 8f,
        };

        public static SpeciesProfile For(Species species) => species == Species.Wolf ? Wolf : Elk;
    }
}
