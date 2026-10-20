using System;
using System.Numerics;
using EvoSim.Core.Animals;
using EvoSim.Core.Brains;
using EvoSim.Core.Energy;
using EvoSim.Core.Environment;
using EvoSim.Core.Random;
using EvoSim.Core.Spatial;
using EvoSim.Core.Systems;

namespace EvoSim.Core
{
    /// <summary>
    /// The whole simulation state and its fixed-step update. Everything a run depends
    /// on is reachable from here, so two worlds built with the same seed, terrain and
    /// configuration stay identical tick for tick.
    /// </summary>
    public sealed class World
    {
        public SimConfig Config { get; }
        public HeightField Terrain { get; }
        public ForageField Forage { get; }
        public WaterField Water { get; }
        public AnimalStore Animals { get; } = new AnimalStore();
        public SpatialGrid Grid { get; }

        public long Tick { get; private set; }
        public double TimeSeconds => Tick * (double)Config.TickSeconds;

        Pcg32 _rng;
        readonly IBrain[] _brains = { new WanderBrain(), new WanderBrain() };
        readonly SpeciesProfile[] _profiles = { SpeciesProfile.Elk, SpeciesProfile.Wolf };
        readonly ISimSystem[] _systems =
        {
            new BrainSystem(),
            new MovementSystem(),
            new GrazingSystem(),
            new MetabolismSystem(),
            new AgingSystem(),
            new ForageSystem(),
        };

        /// <param name="forage">Forage map; without one, uniform forage of <see cref="SimConfig.DefaultForageGramsPerSquareMetre"/>.</param>
        /// <param name="water">Distance-to-water map; without one, water is everywhere.</param>
        public World(SimConfig config, HeightField terrain, ForageField forage = null, WaterField water = null)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            Terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
            Forage = forage ?? ForageField.Uniform(terrain.SizeMeters, config.DefaultForageGramsPerSquareMetre);
            Water = water ?? WaterField.Everywhere(terrain.SizeMeters);
            Grid = new SpatialGrid(terrain.SizeMeters, config.GridCellMeters);
            _rng = new Pcg32(config.Seed);
        }

        public SpeciesProfile Profile(Species species) => _profiles[(int)species];

        public IBrain Brain(Species species) => _brains[(int)species];

        /// <summary>Replaces the brain used by every animal of a species.</summary>
        public void SetBrain(Species species, IBrain brain) =>
            _brains[(int)species] = brain ?? throw new ArgumentNullException(nameof(brain));

        /// <summary>Places the configured starting populations on walkable ground.</summary>
        public void Populate()
        {
            Spawn(Species.Elk, Config.InitialElk);
            Spawn(Species.Wolf, Config.InitialWolves);
            Grid.Build(Animals.Position, Animals.Count);
        }

        public void Spawn(Species species, int count)
        {
            var profile = Profile(species);
            for (int n = 0; n < count; n++)
            {
                Vector2 pos = RandomWalkablePoint(profile.MaxSlopeDegrees * 0.5f);
                var sex = _rng.Chance(0.5f) ? Sex.Male : Sex.Female;
                float mass = profile.AdultMassKg * _rng.Range(0.85f, 1.15f);
                float capacity = Bioenergetics.ReserveCapacityJoules(mass, profile.FatFraction);
                float age = _rng.Range(1f, profile.LifespanYears * 0.6f) * AgingSystem.SecondsPerYear;
                int i = Animals.Add(species, sex, pos, mass, capacity * _rng.Range(0.6f, 0.9f), capacity, age,
                    _rng.Fork((ulong)Animals.Count + 1));
                Animals.Heading[i] = _rng.Range(0f, 2f * (float)Math.PI);
            }
        }

        Vector2 RandomWalkablePoint(float maxSlope)
        {
            float size = Terrain.SizeMeters;
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                var p = new Vector2(_rng.Range(0f, size), _rng.Range(0f, size));
                if (Terrain.SlopeDegrees(p) <= maxSlope) return p;
            }
            throw new InvalidOperationException("No walkable ground found for spawning.");
        }

        /// <summary>Advances the simulation by one fixed tick.</summary>
        public void Step()
        {
            float dt = Config.TickSeconds;
            Grid.Build(Animals.Position, Animals.Count);
            foreach (var system in _systems) system.Step(this, dt);
            Animals.Compact();
            Tick++;
        }

        /// <summary>
        /// FNV-1a hash over the state that matters for determinism: tick, ids, species,
        /// positions, energy and total forage (bit patterns, not rounded values).
        /// </summary>
        public ulong ComputeStateHash()
        {
            ulong h = 14695981039346656037UL;
            void Mix(ulong v)
            {
                for (int b = 0; b < 8; b++)
                {
                    h ^= (v >> (8 * b)) & 0xFF;
                    h *= 1099511628211UL;
                }
            }

            Mix((ulong)Tick);
            Mix((ulong)Animals.Count);
            for (int i = 0; i < Animals.Count; i++)
            {
                Mix((ulong)Animals.Id[i]);
                Mix(Animals.Species[i] == Species.Wolf ? 1UL : 0UL);
                Mix((ulong)BitConverter.SingleToInt32Bits(Animals.Position[i].X));
                Mix((ulong)BitConverter.SingleToInt32Bits(Animals.Position[i].Y));
                Mix((ulong)BitConverter.SingleToInt32Bits(Animals.EnergyJoules[i]));
            }
            Mix((ulong)BitConverter.DoubleToInt64Bits(Forage.TotalKilograms()));
            return h;
        }
    }
}
