using System;
using System.Numerics;

namespace EvoSim.Core.Environment
{
    /// <summary>
    /// Standing forage (grasses and forbs, grams of dry matter per square metre) on a
    /// square grid of cells covering the study area. Each cell starts at its capacity,
    /// grazing removes biomass, and it grows back logistically towards capacity.
    /// World coordinates run x = east and y = north from the south-west corner; row 0 of
    /// the source data is the north edge, as in <see cref="HeightField"/>.
    /// </summary>
    public sealed class ForageField
    {
        readonly float[] _capacity;
        readonly float[] _biomass;

        /// <summary>Biomass a grazed-out cell keeps as a share of its capacity (roots, stubble), so it can regrow.</summary>
        public const float ResidualFraction = 0.02f;

        public int Resolution { get; }
        public float SizeMeters { get; }
        public float CellMeters { get; }
        public float CellAreaSquareMeters => CellMeters * CellMeters;

        public ForageField(float[] capacityNorthFirst, int resolution, float sizeMeters)
        {
            if (resolution < 1) throw new ArgumentOutOfRangeException(nameof(resolution));
            if (capacityNorthFirst.Length != resolution * resolution)
                throw new ArgumentException("Capacity array does not match the resolution.", nameof(capacityNorthFirst));
            _capacity = capacityNorthFirst;
            _biomass = (float[])capacityNorthFirst.Clone();
            Resolution = resolution;
            SizeMeters = sizeMeters;
            CellMeters = sizeMeters / resolution;
        }

        /// <summary>
        /// Reads the 16-bit little-endian RAW written by tools/vegetation/build_forage.py:
        /// one value per cell, north row first, <paramref name="gramsPerUnit"/> g/m² per step.
        /// </summary>
        public static ForageField FromR16(byte[] raw, int resolution, float sizeMeters, float gramsPerUnit)
        {
            if (raw.Length != resolution * resolution * 2)
                throw new ArgumentException("RAW size does not match the resolution.", nameof(raw));
            var capacity = new float[resolution * resolution];
            for (int i = 0; i < capacity.Length; i++)
                capacity[i] = (raw[2 * i] | (raw[2 * i + 1] << 8)) * gramsPerUnit;
            return new ForageField(capacity, resolution, sizeMeters);
        }

        /// <summary>The same capacity everywhere; for tests and maps without forage data.</summary>
        public static ForageField Uniform(float sizeMeters, float gramsPerSquareMetre, int resolution = 50)
        {
            var capacity = new float[resolution * resolution];
            for (int i = 0; i < capacity.Length; i++) capacity[i] = gramsPerSquareMetre;
            return new ForageField(capacity, resolution, sizeMeters);
        }

        /// <summary>Index of the cell holding a world position (clamped to the grid).</summary>
        public int CellIndex(Vector2 p)
        {
            int col = Math.Clamp((int)(p.X / CellMeters), 0, Resolution - 1);
            int row = Math.Clamp((int)((SizeMeters - p.Y) / CellMeters), 0, Resolution - 1);
            return row * Resolution + col;
        }

        public float BiomassAt(Vector2 p) => _biomass[CellIndex(p)];

        public float CapacityAt(Vector2 p) => _capacity[CellIndex(p)];

        /// <summary>Removes up to <paramref name="grams"/> from the cell at p and returns what was eaten.</summary>
        public float Graze(Vector2 p, float grams)
        {
            if (grams <= 0f) return 0f;
            int i = CellIndex(p);
            float floor = _capacity[i] * ResidualFraction;
            float available = Math.Max(_biomass[i] - floor, 0f) * CellAreaSquareMeters;
            float eaten = Math.Min(grams, available);
            _biomass[i] -= eaten / CellAreaSquareMeters;
            return eaten;
        }

        /// <summary>
        /// Logistic regrowth over <paramref name="dtSeconds"/>: dB/dt = r·B·(1 − B/K) with r in
        /// 1/day. Called every simulated minute or so, where one Euler step is accurate.
        /// </summary>
        public void Regrow(float dtSeconds, float ratePerDay)
        {
            float r = ratePerDay * dtSeconds / 86400f;
            for (int i = 0; i < _biomass.Length; i++)
            {
                float k = _capacity[i];
                if (k <= 0f) continue;
                float b = Math.Max(_biomass[i], k * ResidualFraction);
                b += r * b * (1f - b / k);
                _biomass[i] = Math.Min(b, k);
            }
        }

        /// <summary>Total standing forage in kilograms.</summary>
        public double TotalKilograms()
        {
            double sum = 0;
            foreach (float b in _biomass) sum += b;
            return sum * CellAreaSquareMeters / 1000.0;
        }
    }
}
