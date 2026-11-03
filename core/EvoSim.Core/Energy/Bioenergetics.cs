using System;

namespace EvoSim.Core.Energy
{
    /// <summary>
    /// Mammalian energy and water budget from published allometric relationships, so costs
    /// follow body size instead of hand-tuned constants.
    /// </summary>
    public static class Bioenergetics
    {
        /// <summary>Energy density of body fat, joules per kilogram.</summary>
        public const float FatJoulesPerKg = 39e6f;

        /// <summary>
        /// Energy stored per gram of forage dry matter eaten: metabolizable energy of
        /// temperate range grasses, about 8 MJ/kg, times 0.75 for turning it into reserves.
        /// </summary>
        public const float ForageJoulesPerGram = 8000f * 0.75f;

        /// <summary>
        /// Energy stored per kilogram of meat eaten: about 7 MJ/kg for elk carcass tissue
        /// (lean meat, fat and organs) at 85 % assimilation.
        /// </summary>
        public const float MeatJoulesPerKg = 7e6f * 0.85f;

        /// <summary>
        /// Energy to build a kilogram of new body tissue, its own energy content plus the cost
        /// of synthesis (about 7 MJ/kg for mammalian growth).
        /// </summary>
        public const float TissueJoulesPerKg = 7e6f;

        /// <summary>Share of a prey animal's mass a carcass offers as food.</summary>
        public const float EdibleFraction = 0.65f;

        const float Gravity = 9.81f;
        const float MuscleEfficiency = 0.25f;

        /// <summary>
        /// Basal metabolic rate in watts: Kleiber's law, 70 kcal/day × M^0.75
        /// (3.39 W × M^0.75 with M in kg).
        /// </summary>
        public static float BasalWatts(float massKg) => 3.39f * (float)Math.Pow(massKg, 0.75);

        /// <summary>
        /// Net cost of transport in J/(kg·m) for running mammals:
        /// 10.7 × M^-0.316 (Taylor, Heglund &amp; Maloiy 1982).
        /// </summary>
        public static float CostOfTransport(float massKg) => 10.7f * (float)Math.Pow(massKg, -0.316);

        /// <summary>Extra power for moving at <paramref name="speed"/> m/s on level ground.</summary>
        public static float LocomotionWatts(float massKg, float speed) => CostOfTransport(massKg) * massKg * speed;

        /// <summary>Extra power for climbing at <paramref name="verticalSpeed"/> m/s (zero when descending).</summary>
        public static float ClimbWatts(float massKg, float verticalSpeed) =>
            verticalSpeed > 0f ? massKg * Gravity * verticalSpeed / MuscleEfficiency : 0f;

        /// <summary>Energy an animal can store as fat, assuming a fixed fat fraction of body mass.</summary>
        public static float ReserveCapacityJoules(float massKg, float fatFraction) => massKg * fatFraction * FatJoulesPerKg;

        /// <summary>
        /// Water lost per day at rest, litres: 0.12 × M^0.8, about 5 % of body mass a day for
        /// an elk in summer and 2.6 L for a wolf. Exertion raises it with the metabolic rate.
        /// </summary>
        public static float WaterLossLitresPerDay(float massKg) => 0.12f * (float)Math.Pow(massKg, 0.8);
    }
}
