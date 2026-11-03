using System;
using System.Collections.Generic;
using System.Numerics;
using EvoSim.Core.Animals;
using EvoSim.Core.Energy;

namespace EvoSim.Core.Brains
{
    /// <summary>How pressing each need is, 0 (satisfied) to 1 (desperate).</summary>
    public struct Needs
    {
        public float Hunger;
        public float Thirst;
        public float Fatigue;
        public float Fear;
        public float Mating;
    }

    /// <summary>
    /// Utility-based brain: every decision tick it scores the actions that would meet the
    /// animal's needs, keeps its current action unless another clearly beats it, and
    /// turns the winner into a movement intent. Between decisions it only steers towards
    /// or away from its current target. Species brains supply the scores and actions.
    /// </summary>
    public abstract class NeedsBrain : IBrain
    {
        /// <summary>Score bonus for the current action, so animals do not flicker between close options.</summary>
        protected const float Hysteresis = 1.2f;
        /// <summary>Distance at which water, a carcass or a mate counts as reached.</summary>
        protected const float ReachMeters = 3f;
        /// <summary>Thirst above which water outweighs fear.</summary>
        protected const float DesperateThirst = 0.85f;
        /// <summary>Distance from the map edge at which a fleeing animal starts turning back inwards.</summary>
        protected const float EdgeMargin = 150f;
        const int RouteDirections = 16;
        const float RouteStepMeters = 8f;

        protected readonly List<int> Nearby = new List<int>();

        public void Think(World world, int index, ref Intent intent)
        {
            var a = world.Animals;
            int decisionTicks = Math.Max(1, (int)Math.Round(world.Config.DecisionSeconds / world.Config.TickSeconds));
            bool decide = intent.Activity == Activity.Idle || (world.Tick + a.Id[index]) % decisionTicks == 0;
            if (decide) Decide(world, index, ref intent);
            else Steer(world, index, ref intent);
            // The route to water has already been checked against the slope limit.
            if (intent.Activity != Activity.Drink) intent.Direction = AvoidObstacles(world, index, intent.Direction);
        }

        protected abstract void Decide(World world, int index, ref Intent intent);

        /// <summary>Per-tick update between decisions: follow a moving target, stop at a goal.</summary>
        protected virtual void Steer(World world, int index, ref Intent intent)
        {
            var a = world.Animals;
            var pos = a.Position[index];
            if (intent.TargetId != 0 && (intent.Activity == Activity.Hunt || intent.Activity == Activity.Mate || intent.Activity == Activity.Follow))
            {
                int t = a.IndexOf(intent.TargetId);
                if (t < 0 || !a.IsAlive(t)) return;
                var to = a.Position[t] - pos;
                if (intent.Activity == Activity.Hunt)
                    to += a.Velocity[t] * Math.Min(to.Length() / Math.Max(world.Profile(a.Species[index]).RunSpeed, 1f), 3f);
                intent.Direction = Normalized(to);
            }
            else if (intent.Activity == Activity.Flee && intent.TargetId != 0)
            {
                int t = a.IndexOf(intent.TargetId);
                if (t >= 0 && a.IsAlive(t)) intent.Direction = Normalized(Normalized(pos - a.Position[t]) + AwayFromEdge(world, pos));
            }
            else if (intent.Activity == Activity.Drink && intent.Pace > 0f)
            {
                if (world.Water.CanDrink(pos, ReachMeters)) Stop(ref intent);
            }
            else if (intent.Pace >= 0.5f && intent.Goal != Vector2.Zero && Vector2.Distance(pos, intent.Goal) < ReachMeters)
            {
                intent.Pace = 0.15f;  // arrived: browse slowly on
            }
        }

        public static Needs ComputeNeeds(World world, int i)
        {
            var a = world.Animals;
            float stored = a.EnergyJoules[i] + a.GutKg[i] * Bioenergetics.MeatJoulesPerKg;
            return new Needs
            {
                Hunger = Math.Clamp(1f - stored / Math.Max(a.EnergyCapacity[i], 1f), 0f, 1f),
                Thirst = Math.Clamp(1f - a.WaterLitres[i] / Math.Max(a.WaterCapacity[i], 1e-3f), 0f, 1f),
                Fatigue = a.Fatigue[i],
                Mating = world.ReadyToBreed(i) ? 0.6f : 0f,
            };
        }

        protected static float SenseRadius(World world, int i) =>
            world.Profile(world.Animals.Species[i]).SenseRadius * world.Animals.Genome[i].Sense;

        /// <summary>Nearest animal of the same species and the other sex within the sense radius that is ready to breed, or -1.</summary>
        protected int NearestMate(World world, int i)
        {
            var a = world.Animals;
            Nearby.Clear();
            world.Grid.Query(a.Position[i], SenseRadius(world, i), Nearby);
            int best = -1;
            float bestD2 = float.MaxValue;
            foreach (int j in Nearby)
            {
                if (j == i || !a.IsAlive(j) || a.Species[j] != a.Species[i] || a.Sex[j] == a.Sex[i] || !world.ReadyToBreed(j)) continue;
                float d2 = Vector2.DistanceSquared(a.Position[i], a.Position[j]);
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    best = j;
                }
            }
            return best;
        }

        /// <summary>
        /// Score for drinking: rises with the square of thirst, and once an animal is
        /// drinking at the bank it keeps on until it is nearly full.
        /// </summary>
        protected static float DrinkScore(World world, int i, float thirst, in Intent intent)
        {
            float s = thirst > 0.2f ? 2.2f * thirst * thirst : 0f;
            // Near dying of thirst an animal goes to water whatever is watching it.
            if (thirst > DesperateThirst) s += 1.5f * (thirst - DesperateThirst) / (1f - DesperateThirst);
            if (intent.Activity == Activity.Drink)
            {
                s *= Hysteresis;
                if (thirst > 0.03f && world.Water.CanDrink(world.Animals.Position[i], ReachMeters)) s = Math.Max(s, 1.5f);
            }
            return s;
        }

        /// <summary>Head for water: stand and drink at the bank, otherwise walk down the distance field.</summary>
        protected static void GoDrink(World world, int i, float thirst, ref Intent intent)
        {
            var pos = world.Animals.Position[i];
            intent.Activity = Activity.Drink;
            intent.TargetId = 0;
            intent.Goal = Vector2.Zero;
            if (world.Water.CanDrink(pos, ReachMeters))
            {
                intent.Direction = Vector2.Zero;
                intent.Pace = 0f;
                return;
            }
            intent.Direction = RouteToWater(world, i);
            intent.Pace = thirst > 0.75f ? 1.6f : 1f;
        }

        /// <summary>
        /// The next step on the way to water: of the places a few metres away that the animal
        /// can reach without climbing a slope too steep for it, the one with the shortest walk
        /// left. The gradient of the distance map is no use at a cliff, where it points straight
        /// over the edge at the much shorter walk from below, and animals stalled there.
        /// </summary>
        public static Vector2 RouteToWater(World world, int i)
        {
            var a = world.Animals;
            var pos = a.Position[i];
            var terrain = world.Terrain;
            float maxRise = (float)Math.Tan(world.Profile(a.Species[i]).MaxSlopeDegrees * Math.PI / 180.0);
            float here = terrain.HeightAt(pos);
            float best = world.Water.DistanceAt(pos);
            var bestDir = Vector2.Zero;
            for (int k = 0; k < RouteDirections; k++)
            {
                float angle = k * 2f * (float)Math.PI / RouteDirections;
                var dir = HeadingVector(angle);
                var p = pos + dir * RouteStepMeters;
                if (!terrain.Contains(p)) continue;
                var mid = pos + dir * (RouteStepMeters * 0.5f);
                if (Math.Abs(terrain.HeightAt(p) - here) > maxRise * RouteStepMeters) continue;
                if (Math.Abs(terrain.HeightAt(mid) - here) > maxRise * RouteStepMeters * 0.5f) continue;
                float d = world.Water.DistanceAt(p);
                if (d < best)
                {
                    best = d;
                    bestDir = dir;
                }
            }
            // Boxed in: wander on rather than stand still until thirst kills.
            if (bestDir == Vector2.Zero && !world.Water.CanDrink(pos, ReachMeters))
                bestDir = HeadingVector(a.Rng[i].Range(0f, 2f * (float)Math.PI));
            return bestDir;
        }

        protected static void Rest(ref Intent intent)
        {
            intent.Activity = Activity.Rest;
            intent.TargetId = 0;
            intent.Goal = Vector2.Zero;
            Stop(ref intent);
        }

        protected static void Stop(ref Intent intent)
        {
            intent.Direction = Vector2.Zero;
            intent.Pace = 0f;
        }

        /// <summary>Walk towards the mother when a young animal strays.</summary>
        protected static bool FollowMother(World world, int i, ref Intent intent)
        {
            var a = world.Animals;
            if (world.IsAdult(i) || a.MotherId[i] == 0) return false;
            int m = a.IndexOf(a.MotherId[i]);
            if (m < 0 || !a.IsAlive(m)) return false;
            float d = Vector2.Distance(a.Position[i], a.Position[m]);
            if (d < 12f) return false;
            intent.Activity = Activity.Follow;
            intent.TargetId = a.Id[m];
            intent.Direction = Normalized(a.Position[m] - a.Position[i]);
            intent.Pace = d > 60f ? 1.8f : 1.1f;
            return true;
        }

        /// <summary>
        /// A push back into the map, growing towards the edge. The study area has no outside,
        /// so without it fleeing animals run into the border and are caught there.
        /// </summary>
        protected static Vector2 AwayFromEdge(World world, Vector2 pos)
        {
            float size = world.Terrain.SizeMeters;
            float Push(float near, float far) =>
                near < EdgeMargin ? 1f - near / EdgeMargin : far < EdgeMargin ? -(1f - far / EdgeMargin) : 0f;
            return new Vector2(Push(pos.X, size - pos.X), Push(pos.Y, size - pos.Y)) * 1.5f;
        }

        /// <summary>Turn away from slopes the species cannot climb and from the map edge.</summary>
        protected static Vector2 AvoidObstacles(World world, int i, Vector2 dir)
        {
            if (dir == Vector2.Zero) return dir;
            var terrain = world.Terrain;
            var pos = world.Animals.Position[i];
            float maxSlope = world.Profile(world.Animals.Species[i]).MaxSlopeDegrees;
            const float Look = 6f;
            bool Ok(Vector2 d)
            {
                var p = pos + d * Look;
                return terrain.Contains(p) && terrain.SlopeDegrees(p) <= maxSlope;
            }
            if (Ok(dir)) return dir;
            foreach (float turn in TurnAngles)
            {
                var d = Rotate(dir, turn);
                if (Ok(d)) return d;
            }
            return -dir;
        }

        static readonly float[] TurnAngles = { 0.6f, -0.6f, 1.2f, -1.2f, 1.9f, -1.9f };

        protected static Vector2 Rotate(Vector2 v, float radians)
        {
            float c = (float)Math.Cos(radians), s = (float)Math.Sin(radians);
            return new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c);
        }

        protected static Vector2 Normalized(Vector2 v)
        {
            float l = v.Length();
            return l > 1e-5f ? v / l : Vector2.Zero;
        }

        protected static Vector2 HeadingVector(float heading) => new Vector2((float)Math.Cos(heading), (float)Math.Sin(heading));
    }
}
