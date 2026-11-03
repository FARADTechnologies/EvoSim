using System;
using System.Numerics;
using EvoSim.Core.Animals;
using EvoSim.Core.Brains;
using EvoSim.Core.Energy;
using EvoSim.Core.Environment;
using EvoSim.Core.Genetics;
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
        public CarcassStore Carcasses { get; } = new CarcassStore();
        public SpatialGrid Grid { get; }

        public long Tick { get; private set; }
        public double TimeSeconds => Tick * (double)Config.TickSeconds;

        /// <summary>Births per species since the start.</summary>
        public readonly long[] Births = new long[2];
        /// <summary>Deaths per species and <see cref="DeathCause"/> since the start.</summary>
        public readonly long[,] Deaths = new long[2, 6];
        public long Kills;
        public long Conceptions;

        /// <summary>Called just before an animal is marked dead, with its index and the cause.</summary>
        public event Action<int, DeathCause> AnimalDying;

        Pcg32 _rng;
        readonly IBrain[] _brains = { new GrazerBrain(), new PredatorBrain() };
        readonly SpeciesProfile[] _profiles = { SpeciesProfile.Elk, SpeciesProfile.Wolf };
        readonly ISimSystem[] _systems =
        {
            new BrainSystem(),
            new MovementSystem(),
            new GrazingSystem(),
            new DrinkingSystem(),
            new PredationSystem(),
            new MetabolismSystem(),
            new ReproductionSystem(),
            new AgingSystem(),
            new CarcassSystem(),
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

        public bool IsAdult(int i) =>
            Animals.AgeSeconds[i] >= Profile(Animals.Species[i]).MaturityYears * AgingSystem.SecondsPerYear;

        /// <summary>Adult, not pregnant, past its breeding interval, and in good enough condition.</summary>
        public bool ReadyToBreed(int i)
        {
            var a = Animals;
            return a.IsAlive(i) && IsAdult(i) && !a.IsPregnant(i) && a.BreedCooldown[i] <= 0f
                   && a.EnergyJoules[i] >= 0.5f * a.EnergyCapacity[i]
                   && a.WaterLitres[i] >= 0.3f * a.WaterCapacity[i];
        }

        /// <summary>Records a death; a dead grazer leaves a carcass that carnivores can feed on.</summary>
        public void Die(int i, DeathCause cause)
        {
            var a = Animals;
            if (!a.IsAlive(i)) return;
            AnimalDying?.Invoke(i, cause);
            a.Kill(i, cause);
            Deaths[(int)a.Species[i], (int)cause]++;
            if (Profile(a.Species[i]).Diet == Diet.Grazer)
                Carcasses.Add(a.Species[i], a.Position[i], a.MassKg[i] * Bioenergetics.EdibleFraction);
        }

        /// <summary>
        /// Adds an animal with the given genome: adult mass from species, sex and size gene;
        /// reserve and water capacity from its current mass; water reserve full.
        /// </summary>
        public int AddAnimal(Species species, Sex sex, Vector2 position, Genome genome, float massKg, float energyJoules, float ageSeconds, Pcg32 rng)
        {
            var p = Profile(species);
            float capacity = Bioenergetics.ReserveCapacityJoules(massKg, p.FatFraction);
            int i = Animals.Add(species, sex, position, massKg, Math.Min(energyJoules, capacity), capacity, ageSeconds, rng);
            Animals.Genome[i] = genome;
            Animals.AdultMassKg[i] = p.AdultMassOf(sex) * genome.Size;
            Animals.WaterCapacity[i] = massKg * p.WaterReservePerKg;
            Animals.WaterLitres[i] = Animals.WaterCapacity[i];
            Animals.Heading[i] = _rng.Range(0f, 2f * (float)Math.PI);
            return i;
        }

        /// <summary>Places the configured starting populations: elk in herds on good forage, wolves as one pack.</summary>
        public void Populate()
        {
            SpawnGroups(Species.Elk, Config.InitialElk, Config.ElkHerdSize);
            SpawnGroups(Species.Wolf, Config.InitialWolves, Config.WolfPackSize);
            Grid.Build(Animals.Position, Animals.Count);
        }

        public void Spawn(Species species, int count) => SpawnGroups(species, count, count);

        void SpawnGroups(Species species, int count, int groupSize)
        {
            var profile = Profile(species);
            groupSize = Math.Max(1, groupSize);
            Vector2 centre = Vector2.Zero;
            for (int n = 0; n < count; n++)
            {
                if (n % groupSize == 0) centre = RandomWalkablePoint(profile.MaxSlopeDegrees * 0.5f, species == Species.Elk);
                var pos = Terrain.Clamp(centre + new Vector2(_rng.Range(-40f, 40f), _rng.Range(-40f, 40f)));
                var sex = _rng.Chance(0.5f) ? Sex.Male : Sex.Female;
                var genome = Genome.Random(ref _rng, Config.FoundingGeneSigma);
                // Founders are adults of mixed ages, already at their adult mass.
                float age = _rng.Range(profile.MaturityYears, profile.LifespanYears * 0.6f) * AgingSystem.SecondsPerYear;
                float mass = profile.AdultMassOf(sex) * genome.Size;
                float capacity = Bioenergetics.ReserveCapacityJoules(mass, profile.FatFraction);
                int i = AddAnimal(species, sex, pos, genome, mass, capacity * _rng.Range(0.6f, 0.9f), age,
                    _rng.Fork((ulong)Animals.Count + 1));
                Animals.WaterLitres[i] = Animals.WaterCapacity[i] * _rng.Range(0.7f, 1f);
                // Stagger breeding so the founders do not all give birth at once.
                Animals.BreedCooldown[i] = _rng.Range(0f, profile.BreedingIntervalDays) * 86400f;
            }
        }

        Vector2 RandomWalkablePoint(float maxSlope, bool needsForage)
        {
            float size = Terrain.SizeMeters;
            for (int attempt = 0; attempt < 2000; attempt++)
            {
                var p = new Vector2(_rng.Range(0f, size), _rng.Range(0f, size));
                if (Terrain.SlopeDegrees(p) > maxSlope) continue;
                if (needsForage && attempt < 1500 && Forage.BiomassAt(p) < 120f) continue;
                return p;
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
        /// positions, energy, genomes, total forage and carcass meat (bit patterns, not
        /// rounded values).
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
                for (int k = 0; k < Genome.GeneCount; k++)
                    Mix((ulong)BitConverter.SingleToInt32Bits(Animals.Genome[i][k]));
            }
            Mix((ulong)BitConverter.DoubleToInt64Bits(Forage.TotalKilograms()));
            Mix((ulong)BitConverter.SingleToInt32Bits(Carcasses.TotalMeatKg()));
            return h;
        }
    }
}
