using System;
using System.Numerics;
using EvoSim.Core.Animals;

namespace EvoSim.Core.Brains
{
    /// <summary>
    /// Elk: flee predators inside their flight distance, drink when thirsty, rest when
    /// tired, seek a mate when ready, and otherwise graze, moving on to better forage
    /// when the patch underfoot is poor and keeping near the herd. Young elk follow their
    /// mother.
    /// </summary>
    public sealed class GrazerBrain : NeedsBrain
    {
        /// <summary>Forage (g/m²) below which a patch is not worth staying on.</summary>
        public float PoorForage = 40f;

        protected override void Decide(World world, int i, ref Intent intent)
        {
            var a = world.Animals;
            var profile = world.Profile(a.Species[i]);
            var g = a.Genome[i];
            var pos = a.Position[i];
            var needs = ComputeNeeds(world, i);

            // Perception: predators and herd mates within the sense radius.
            Nearby.Clear();
            world.Grid.Query(pos, SenseRadius(world, i), Nearby);
            float flight = profile.FlightDistance / g.Boldness;
            var away = Vector2.Zero;
            int nearestPredator = 0;
            float nearestD = float.MaxValue;
            var herd = Vector2.Zero;
            int herdCount = 0;
            foreach (int j in Nearby)
            {
                if (j == i || !a.IsAlive(j)) continue;
                var d = a.Position[j] - pos;
                float dist = d.Length();
                if (world.Profile(a.Species[j]).Diet == Diet.Carnivore)
                {
                    // A hunting wolf is run from at full flight distance; prey lets a resting or
                    // feeding one come much closer, or a pack at a kill would cut it off from water.
                    float range = flight * ThreatRange(a.Intent[j].Activity);
                    if (dist < range)
                    {
                        needs.Fear = Math.Max(needs.Fear, 1f - dist / range);
                        away -= d / Math.Max(dist * dist, 1f);
                    }
                    if (dist < nearestD)
                    {
                        nearestD = dist;
                        nearestPredator = a.Id[j];
                    }
                }
                else if (a.Species[j] == a.Species[i])
                {
                    herd += a.Position[j];
                    herdCount++;
                }
            }

            var currentActivity = intent.Activity;
            float Score(Activity act, float s) => act == currentActivity ? s * Hysteresis : s;
            float flee = needs.Fear > 0f ? 2f + needs.Fear : 0f;
            float drink = DrinkScore(world, i, needs.Thirst, intent);
            float rest = needs.Fatigue > 0.3f ? Score(Activity.Rest, 1.3f * needs.Fatigue) : 0f;
            float mate = Score(Activity.Mate, needs.Mating * (1f - needs.Hunger));
            float graze = Score(Activity.Graze, 0.15f + needs.Hunger);

            if (flee > 0f && flee >= Math.Max(drink, Math.Max(rest, graze)))
            {
                intent.Activity = Activity.Flee;
                intent.TargetId = nearestPredator;
                intent.Goal = Vector2.Zero;
                // Run away from the predators, and towards the herd: there is safety in numbers.
                var herdDir = herdCount > 0 ? Normalized(herd / herdCount - pos) * 0.3f : Vector2.Zero;
                intent.Direction = Normalized(Normalized(away) + herdDir + AwayFromEdge(world, pos));
                intent.Pace = 2f;
                return;
            }
            if (FollowMother(world, i, ref intent)) return;
            if (drink >= Math.Max(rest, Math.Max(mate, graze)))
            {
                GoDrink(world, i, needs.Thirst, ref intent);
                return;
            }
            if (rest >= Math.Max(mate, graze))
            {
                Rest(ref intent);
                return;
            }
            if (mate > graze)
            {
                int m = NearestMate(world, i);
                if (m >= 0)
                {
                    intent.Activity = Activity.Mate;
                    intent.TargetId = a.Id[m];
                    intent.Goal = Vector2.Zero;
                    float d = Vector2.Distance(pos, a.Position[m]);
                    intent.Direction = d > ReachMeters ? Normalized(a.Position[m] - pos) : Vector2.Zero;
                    intent.Pace = d > ReachMeters ? 1f : 0f;
                    return;
                }
            }
            Graze(world, i, herdCount > 0 ? herd / herdCount : pos, ref intent);
        }

        /// <summary>Share of its flight distance at which a grazer reacts to a predator doing this.</summary>
        static float ThreatRange(Activity predatorActivity)
        {
            switch (predatorActivity)
            {
                case Activity.Hunt: return 1f;
                case Activity.Walk: return 0.6f;  // roaming, may be looking for prey
                default: return 0.3f;             // resting, feeding, drinking
            }
        }

        void Graze(World world, int i, Vector2 herdCentre, ref Intent intent)
        {
            var a = world.Animals;
            var profile = world.Profile(a.Species[i]);
            var pos = a.Position[i];
            ref var rng = ref a.Rng[i];
            intent.Activity = Activity.Graze;
            intent.TargetId = 0;

            // Too far from the herd: walk back first. Sociable animals keep closer.
            float herdRange = profile.GroupRadius * (2f - Math.Min(a.Genome[i].Sociability, 1.9f));
            if (Vector2.Distance(pos, herdCentre) > herdRange)
            {
                intent.Goal = herdCentre;
                intent.Direction = Normalized(herdCentre - pos);
                intent.Pace = 1f;
                return;
            }

            if (world.Forage.BiomassAt(pos) >= PoorForage)
            {
                // Good patch: graze, drifting slowly in a wandering direction.
                float heading = a.Heading[i] + rng.NextGaussian() * 0.6f;
                intent.Goal = Vector2.Zero;
                intent.Direction = HeadingVector(heading);
                intent.Pace = 0.15f;
                return;
            }

            // Poor patch: look around and walk to the best forage in sight.
            var best = pos;
            float bestScore = world.Forage.BiomassAt(pos);
            float offset = rng.Range(0f, 2f * (float)Math.PI);
            foreach (float distance in SearchDistances)
            {
                for (int k = 0; k < 8; k++)
                {
                    var p = world.Terrain.Clamp(pos + HeadingVector(offset + k * (float)Math.PI / 4f) * distance);
                    if (world.Terrain.SlopeDegrees(p) > profile.MaxSlopeDegrees) continue;
                    float score = world.Forage.BiomassAt(p) - 0.2f * distance;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = p;
                    }
                }
            }
            intent.Goal = best;
            intent.Direction = Normalized(best - pos);
            intent.Pace = intent.Direction == Vector2.Zero ? 0f : 1f;
        }

        static readonly float[] SearchDistances = { 20f, 60f, 150f };
    }
}
