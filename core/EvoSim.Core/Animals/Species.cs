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

    public enum Diet : byte
    {
        Grazer = 0,
        Carnivore = 1,
    }

    /// <summary>
    /// Species-level values. Individuals differ through their genome, which scales size,
    /// speed, senses, boldness, fertility and sociability around these.
    /// </summary>
    public sealed class SpeciesProfile
    {
        public Species Species;
        public string Name;
        public Diet Diet;

        /// <summary>Mean adult mass across both sexes.</summary>
        public float AdultMassKg;
        /// <summary>How much heavier adult males are than females.</summary>
        public float MaleToFemaleMass;
        public float BirthMassKg;
        public float WalkSpeed;
        public float RunSpeed;
        /// <summary>Seconds of running at full speed before an animal is exhausted.</summary>
        public float EnduranceSeconds;
        public float SenseRadius;
        public float MaxSlopeDegrees;

        /// <summary>Share of body mass that can be stored as fat.</summary>
        public float FatFraction;
        /// <summary>Forage dry matter eaten per day as a share of body mass; zero for non-grazers.</summary>
        public float DailyIntakeFraction;
        /// <summary>Stomach capacity for meat as a share of body mass; zero for grazers.</summary>
        public float GutFraction;
        /// <summary>Water an animal can lose before it dies of thirst, as litres per kilogram of body mass.</summary>
        public float WaterReservePerKg;

        public float MaturityYears;
        public float LifespanYears;
        public float GestationDays;
        public float LitterSize;
        /// <summary>Shortest time between giving birth and conceiving again.</summary>
        public float BreedingIntervalDays;

        /// <summary>Distance at which a grazer of average boldness flees a predator.</summary>
        public float FlightDistance;
        /// <summary>Distance beyond which an animal heads back to its herd or pack.</summary>
        public float GroupRadius;

        /// <summary>
        /// Yellowstone elk: cows about 225 kg and bulls about 320 kg, calves 15 kg at birth;
        /// walk 1.3 m/s, sustained run about 13 m/s; eat about 2.5 % of body mass in dry matter
        /// a day; cows first calve at two to three years after a 245-day gestation, one calf a
        /// year. Elk on the northern range flee wolves at a few hundred metres.
        /// </summary>
        public static readonly SpeciesProfile Elk = new SpeciesProfile
        {
            Species = Species.Elk,
            Name = "Elk",
            Diet = Diet.Grazer,
            AdultMassKg = 250f,
            MaleToFemaleMass = 1.42f,
            BirthMassKg = 15f,
            WalkSpeed = 1.3f,
            RunSpeed = 13f,
            EnduranceSeconds = 300f,
            SenseRadius = 250f,
            MaxSlopeDegrees = 40f,
            FatFraction = 0.12f,
            DailyIntakeFraction = 0.025f,
            GutFraction = 0f,
            WaterReservePerKg = 0.1f,
            MaturityYears = 2f,
            LifespanYears = 15f,
            GestationDays = 245f,
            LitterSize = 1f,
            BreedingIntervalDays = 365f,
            FlightDistance = 150f,
            GroupRadius = 60f,
        };

        /// <summary>
        /// Yellowstone gray wolves average 45–50 kg, pups about 0.45 kg at birth; travel at a
        /// trot of about 2.5 m/s, chase at about 14 m/s for a minute or two; a wolf can gorge
        /// a fifth of its body mass at a kill; litters of four to six after a 63-day gestation.
        /// </summary>
        public static readonly SpeciesProfile Wolf = new SpeciesProfile
        {
            Species = Species.Wolf,
            Name = "Wolf",
            Diet = Diet.Carnivore,
            AdultMassKg = 47f,
            MaleToFemaleMass = 1.2f,
            BirthMassKg = 0.45f,
            WalkSpeed = 2.5f,
            RunSpeed = 14f,
            EnduranceSeconds = 120f,
            SenseRadius = 400f,
            MaxSlopeDegrees = 45f,
            FatFraction = 0.10f,
            DailyIntakeFraction = 0f,
            GutFraction = 0.2f,
            WaterReservePerKg = 0.1f,
            MaturityYears = 2f,
            LifespanYears = 8f,
            GestationDays = 63f,
            LitterSize = 5f,
            BreedingIntervalDays = 365f,
            FlightDistance = 0f,
            GroupRadius = 150f,
        };

        public static SpeciesProfile For(Species species) => species == Species.Wolf ? Wolf : Elk;

        /// <summary>Adult mass of an animal of this sex with an average size gene.</summary>
        public float AdultMassOf(Sex sex) =>
            AdultMassKg * (sex == Sex.Male ? 2f * MaleToFemaleMass : 2f) / (1f + MaleToFemaleMass);
    }
}
