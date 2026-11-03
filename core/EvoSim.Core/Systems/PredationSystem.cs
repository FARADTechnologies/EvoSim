using System;
using System.Collections.Generic;
using System.Numerics;
using EvoSim.Core.Animals;
using EvoSim.Core.Brains;

namespace EvoSim.Core.Systems
{
    /// <summary>
    /// Kills and feeding on carcasses. A hunting predator within striking distance of its
    /// prey brings it down with a probability per second that grows with the number of
    /// pack mates on the same animal, the attackers' mass relative to the prey, and the
    /// prey's vulnerability. Struggling prey occasionally injures an attacker fatally, as
    /// elk kicks do. Carnivores at a carcass eat until their stomach is full.
    /// </summary>
    public sealed class PredationSystem : ISimSystem
    {
        public const float StrikeMeters = 2f;
        /// <summary>Takedown chance per second for one wolf on a prey of equal mass and vulnerability 1.</summary>
        public const float KillRatePerSecond = 0.15f;
        /// <summary>Chance per second that a wolf in contact with an adult elk is fatally injured.</summary>
        public const float InjuryRatePerSecond = 0.0005f;
        /// <summary>Meat a wolf can bolt per second at a carcass.</summary>
        public const float EatKgPerSecond = 0.03f;
        public const float FeedingReachMeters = 2.5f;

        readonly List<int> _attackers = new List<int>();

        public void Step(World world, float dt)
        {
            var a = world.Animals;
            for (int i = 0; i < a.Count; i++)
            {
                if (!a.IsAlive(i)) continue;
                var intent = a.Intent[i];
                if (intent.Activity == Activity.Hunt) Strike(world, i, intent.TargetId, dt);
                else if (intent.Activity == Activity.Eat) Feed(world, i, dt);
            }
        }

        void Strike(World world, int wolf, int targetId, float dt)
        {
            var a = world.Animals;
            int prey = a.IndexOf(targetId);
            if (prey < 0 || !a.IsAlive(prey)) return;
            if (Vector2.Distance(a.Position[wolf], a.Position[prey]) > StrikeMeters) return;

            // Every wolf on this prey and within reach shares one roll per tick: the first in
            // index order rolls for the group, so group size does not change the roll count.
            _attackers.Clear();
            float attackerMass = 0f;
            for (int j = 0; j < a.Count; j++)
            {
                if (!a.IsAlive(j) || a.Intent[j].Activity != Activity.Hunt || a.Intent[j].TargetId != targetId) continue;
                if (Vector2.Distance(a.Position[j], a.Position[prey]) > StrikeMeters * 2f) continue;
                _attackers.Add(j);
                attackerMass += a.MassKg[j];
            }
            if (_attackers.Count == 0 || _attackers[0] != wolf) return;

            float vulnerability = PredatorBrain.Vulnerability(world, prey, a.Genome[wolf].Boldness);
            float strength = (float)Math.Sqrt(attackerMass / Math.Max(a.MassKg[prey], 1f));
            float rate = KillRatePerSecond * vulnerability * strength;
            ref var rng = ref a.Rng[wolf];
            if (rng.Chance(1f - (float)Math.Exp(-rate * dt)))
            {
                world.Die(prey, DeathCause.Predation);
                world.Kills++;
                foreach (int j in _attackers)
                {
                    var ji = a.Intent[j];
                    ji.Activity = Activity.Eat;
                    ji.TargetId = 0;
                    a.Intent[j] = ji;
                }
                return;
            }
            // A struggling adult can kick back.
            if (world.IsAdult(prey) && rng.Chance(InjuryRatePerSecond * dt * _attackers.Count))
                world.Die(_attackers[rng.NextInt(_attackers.Count)], DeathCause.Injury);
        }

        void Feed(World world, int i, float dt)
        {
            var a = world.Animals;
            var p = world.Profile(a.Species[i]);
            if (p.Diet != Diet.Carnivore) return;
            float room = a.MassKg[i] * p.GutFraction - a.GutKg[i];
            if (room <= 0f) return;
            int c = world.Carcasses.Nearest(a.Position[i], FeedingReachMeters);
            if (c < 0) return;
            a.GutKg[i] += world.Carcasses.Eat(c, Math.Min(room, EatKgPerSecond * dt));
        }
    }
}
