using System;
using System.Numerics;

namespace EvoSim.Core.Environment
{
    /// <summary>
    /// Distance to the nearest drinkable water (rivers, perennial creeks, ponds) on a
    /// square grid. Thirsty animals walk down this field to the water's edge.
    /// World coordinates run x = east and y = north from the south-west corner; row 0 of
    /// the source data is the north edge, as in <see cref="HeightField"/>.
    /// </summary>
    public sealed class WaterField
    {
        readonly float[] _distance;

        public int Resolution { get; }
        public float SizeMeters { get; }
        public float CellMeters { get; }

        public WaterField(float[] distanceNorthFirst, int resolution, float sizeMeters)
        {
            if (resolution < 2) throw new ArgumentOutOfRangeException(nameof(resolution));
            if (distanceNorthFirst.Length != resolution * resolution)
                throw new ArgumentException("Distance array does not match the resolution.", nameof(distanceNorthFirst));
            _distance = distanceNorthFirst;
            Resolution = resolution;
            SizeMeters = sizeMeters;
            CellMeters = sizeMeters / resolution;
        }

        /// <summary>
        /// Reads the 16-bit little-endian RAW written by tools/water/build_water.py: one
        /// distance per cell, north row first, <paramref name="metresPerUnit"/> metres per step.
        /// </summary>
        public static WaterField FromR16(byte[] raw, int resolution, float sizeMeters, float metresPerUnit)
        {
            if (raw.Length != resolution * resolution * 2)
                throw new ArgumentException("RAW size does not match the resolution.", nameof(raw));
            var distance = new float[resolution * resolution];
            for (int i = 0; i < distance.Length; i++)
                distance[i] = (raw[2 * i] | (raw[2 * i + 1] << 8)) * metresPerUnit;
            return new WaterField(distance, resolution, sizeMeters);
        }

        /// <summary>Water everywhere: thirst can always be quenched where the animal stands.</summary>
        public static WaterField Everywhere(float sizeMeters) => new WaterField(new float[4], 2, sizeMeters);

        /// <summary>A round lake of the given radius; for tests.</summary>
        public static WaterField Lake(float sizeMeters, Vector2 centre, float radius, int resolution = 100)
        {
            var distance = new float[resolution * resolution];
            float cell = sizeMeters / resolution;
            for (int row = 0; row < resolution; row++)
            for (int col = 0; col < resolution; col++)
            {
                var p = new Vector2((col + 0.5f) * cell, sizeMeters - (row + 0.5f) * cell);
                distance[row * resolution + col] = Math.Max(Vector2.Distance(p, centre) - radius, 0f);
            }
            return new WaterField(distance, resolution, sizeMeters);
        }

        /// <summary>Bilinear distance (m) to the nearest water at a world position.</summary>
        public float DistanceAt(Vector2 p)
        {
            // Cell centres sit at (col + 0.5) * cell east and (row + 0.5) * cell south of the north edge.
            float gx = Math.Clamp(p.X / CellMeters - 0.5f, 0f, Resolution - 1);
            float gy = Math.Clamp((SizeMeters - p.Y) / CellMeters - 0.5f, 0f, Resolution - 1);
            int x0 = Math.Min((int)gx, Resolution - 2);
            int y0 = Math.Min((int)gy, Resolution - 2);
            float fx = gx - x0, fy = gy - y0;
            int i = y0 * Resolution + x0;
            float top = _distance[i] + (_distance[i + 1] - _distance[i]) * fx;
            float bottom = _distance[i + Resolution] + (_distance[i + Resolution + 1] - _distance[i + Resolution]) * fx;
            return top + (bottom - top) * fy;
        }

        /// <summary>Unit direction towards the nearest water, or zero at the water or on a ridge of the field.</summary>
        public Vector2 DirectionToWater(Vector2 p)
        {
            float d = CellMeters;
            float dx = DistanceAt(new Vector2(p.X + d, p.Y)) - DistanceAt(new Vector2(p.X - d, p.Y));
            float dy = DistanceAt(new Vector2(p.X, p.Y + d)) - DistanceAt(new Vector2(p.X, p.Y - d));
            var down = -new Vector2(dx, dy);
            float length = down.Length();
            return length > 1e-4f ? down / length : Vector2.Zero;
        }

        /// <summary>True when water is within <paramref name="reach"/> metres.</summary>
        public bool CanDrink(Vector2 p, float reach) => DistanceAt(p) <= reach;
    }
}
