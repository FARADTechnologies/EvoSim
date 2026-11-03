using System;
using System.Numerics;
using EvoSim.Core.Animals;

namespace EvoSim.Core.Brains
{
    /// <summary>
    /// Wolves: feed at a carcass when there is one, hunt when hungry, choosing the most
    /// vulnerable prey in sight (young, starving or old animals, as Yellowstone wolves do),
    /// roam in search of prey otherwise, drink, rest after a chase, and keep with the pack.
    /// </summary>
    public sealed class PredatorBrain : NeedsBrain
    {
        /// <summary>Hunger above which an average wolf starts to hunt; bolder wolves start earlier.</summary>
        public float HuntHunger = 0.35f;
        /// <summary>Fatigue at which a chase is given up.</summary>
        public float GiveUpFatigue = 0.85f;
        /// <summary>Distance from which the wolf charges at full speed rather than closing in at a trot.</summary>
        public float ChargeDistance = 250f;

        protected override void Decide(World world, int i, ref Intent intent)
        {
            var a = world.Animals;
            var profile = world.Profile(a.Species[i]);
            var g = a.Genome[i];
            var pos = a.Position[i];
            var needs = ComputeNeeds(world, i);
            bool adult = world.IsAdult(i);
            float gutRoom = a.MassKg[i] * profile.GutFraction - a.GutKg[i];

            Nearby.Clear();
            float sense = SenseRadius(world, i);
            world.Grid.Query(pos, sense, Nearby);
            int prey = -1;
            float preyScore = 0f;
            int current = intent.Activity == Activity.Hunt ? a.IndexOf(intent.TargetId) : -1;
            var pack = Vector2.Zero;
            int packCount = 0;
            foreach (int j in Nearby)
            {
                if (j == i || !a.IsAlive(j)) continue;
                var jp = world.Profile(a.Species[j]);
                if (jp.Diet == Diet.Grazer)
                {
                    float score = Vulnerability(world, j, g.Boldness) / (Vector2.Distance(pos, a.Position[j]) + 50f);
                    if (j == current) score *= 1.5f;  // stay on the animal already chased
                    if (score > preyScore)
                    {
                        preyScore = score;
                        prey = j;
                    }
                }
                else if (a.Species[j] == a.Species[i])
                {
                    pack += a.Position[j];
                    packCount++;
                }
            }
            int carcass = gutRoom > 0.5f ? world.Carcasses.Nearest(pos, sense) : -1;

            var currentActivity = intent.Activity;
            float Score(Activity act, float s) => act == currentActivity ? s * Hysteresis : s;
            float huntHunger = Math.Clamp(HuntHunger / g.Boldness, 0.05f, 0.9f);
            bool spent = needs.Fatigue > GiveUpFatigue;
            float eat = carcass >= 0 && needs.Hunger > 0.05f ? Score(Activity.Eat, 0.6f + needs.Hunger) : 0f;
            float hunt = adult && !spent && needs.Hunger > huntHunger ? Score(Activity.Hunt, 0.3f + 1.2f * needs.Hunger) : 0f;
            float drink = DrinkScore(world, i, needs.Thirst, intent);
            float rest = needs.Fatigue > 0.3f ? Score(Activity.Rest, 1.3f * needs.Fatigue) : 0f;
            float mate = Score(Activity.Mate, needs.Mating * (1f - needs.Hunger));
            float roam = 0.1f;

            float top = Math.Max(Math.Max(eat, hunt), Math.Max(Math.Max(drink, rest), Math.Max(mate, roam)));
            if (top == eat && eat > 0f)
            {
                var c = world.Carcasses[carcass];
                float d = Vector2.Distance(pos, c.Position);
                intent.Activity = Activity.Eat;
                intent.TargetId = 0;
                intent.Goal = c.Position;
                intent.Direction = d > ReachMeters * 0.6f ? Normalized(c.Position - pos) : Vector2.Zero;
                intent.Pace = d > ReachMeters * 0.6f ? (d > 200f ? 1.6f : 1f) : 0f;
                return;
            }
            if (top == drink && drink > 0f)
            {
                GoDrink(world, i, needs.Thirst, ref intent);
                return;
            }
            if (FollowMother(world, i, ref intent)) return;
            if (top == rest && rest > 0f)
            {
                Rest(ref intent);
                return;
            }
            if (top == hunt && hunt > 0f)
            {
                if (prey >= 0)
                {
                    float d = Vector2.Distance(pos, a.Position[prey]);
                    intent.Activity = Activity.Hunt;
                    intent.TargetId = a.Id[prey];
                    intent.Goal = Vector2.Zero;
                    intent.Direction = Normalized(a.Position[prey] - pos);
                    intent.Pace = d < ChargeDistance ? 2f : 1.4f;
                    return;
                }
                Roam(world, i, packCount > 0 ? pack / packCount : pos, 1.2f, ref intent);
                return;
            }
            if (top == mate && mate > 0f)
            {
                int m = NearestMate(world, i);
                if (m >= 0)
                {
                    float d = Vector2.Distance(pos, a.Position[m]);
                    intent.Activity = Activity.Mate;
                    intent.TargetId = a.Id[m];
                    intent.Goal = Vector2.Zero;
                    intent.Direction = d > ReachMeters ? Normalized(a.Position[m] - pos) : Vector2.Zero;
                    intent.Pace = d > ReachMeters ? 1f : 0f;
                    return;
                }
            }
            Roam(world, i, packCount > 0 ? pack / packCount : pos, 0.7f, ref intent);
        }

        /// <summary>
        /// How easy a grazer is to bring down, about 0.3 (healthy adult) to 2.5 (starving
        /// calf). Bolder wolves discount the difficulty of large, healthy prey.
        /// </summary>
        public static float Vulnerability(World world, int j, float boldness)
        {
            var a = world.Animals;
            var p = world.Profile(a.Species[j]);
            float condition = a.EnergyJoules[j] / Math.Max(a.EnergyCapacity[j], 1f);
            float v = 1.3f - condition;
            if (!world.IsAdult(j)) v *= 1.6f;
            if (a.AgeSeconds[j] > 0.75f * p.LifespanYears * Systems.AgingSystem.SecondsPerYear) v *= 1.3f;
            if (a.Fatigue[j] > 0.7f) v *= 1.3f;
            return v * (float)Math.Pow(boldness, 0.5);
        }

        /// <summary>Search for prey: a persistent, slowly turning heading, pulled back towards the pack.</summary>
        void Roam(World world, int i, Vector2 packCentre, float pace, ref Intent intent)
        {
            var a = world.Animals;
            var profile = world.Profile(a.Species[i]);
            ref var rng = ref a.Rng[i];
            var pos = a.Position[i];
            float heading = a.Heading[i] + rng.NextGaussian() * 0.25f;
            var dir = HeadingVector(heading);
            float packRange = profile.GroupRadius * (2f - Math.Min(a.Genome[i].Sociability, 1.9f));
            if (Vector2.Distance(pos, packCentre) > packRange)
                dir = Normalized(dir + 2f * Normalized(packCentre - pos));
            intent.Activity = Activity.Walk;
            intent.TargetId = 0;
            intent.Goal = Vector2.Zero;
            intent.Direction = dir;
            intent.Pace = pace;
        }
    }
}
