using System;
using System.Numerics;

namespace EvoSim.Core.Environment
{
    /// <summary>
    /// Square elevation grid in metres. World coordinates run x = east and y = north
    /// from the south-west corner; row 0 of the source data is the north edge.
    /// </summary>
    public sealed class HeightField
    {
        readonly float[] _heights;

        public int Resolution { get; }
        public float SizeMeters { get; }
        public float CellMeters { get; }
        public float MinHeight { get; }
        public float MaxHeight { get; }

        public HeightField(float[] heightsNorthFirst, int resolution, float sizeMeters)
        {
            if (resolution < 2) throw new ArgumentOutOfRangeException(nameof(resolution));
            if (heightsNorthFirst.Length != resolution * resolution)
                throw new ArgumentException("Height array does not match the resolution.", nameof(heightsNorthFirst));
            _heights = heightsNorthFirst;
            Resolution = resolution;
            SizeMeters = sizeMeters;
            CellMeters = sizeMeters / (resolution - 1);
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (float h in heightsNorthFirst)
            {
                if (h < lo) lo = h;
                if (h > hi) hi = h;
            }
            MinHeight = lo;
            MaxHeight = hi;
        }

        /// <summary>Reads the 16-bit little-endian RAW written by tools/terrain/build_terrain.py.</summary>
        public static HeightField FromR16(byte[] raw, int resolution, float sizeMeters, float minHeight, float maxHeight)
        {
            if (raw.Length != resolution * resolution * 2)
                throw new ArgumentException("RAW size does not match the resolution.", nameof(raw));
            var heights = new float[resolution * resolution];
            float scale = (maxHeight - minHeight) / 65535f;
            for (int i = 0; i < heights.Length; i++)
                heights[i] = minHeight + (raw[2 * i] | (raw[2 * i + 1] << 8)) * scale;
            return new HeightField(heights, resolution, sizeMeters);
        }

        public static HeightField Flat(float sizeMeters, float height = 0f, int resolution = 3)
        {
            var heights = new float[resolution * resolution];
            for (int i = 0; i < heights.Length; i++) heights[i] = height;
            return new HeightField(heights, resolution, sizeMeters);
        }

        public bool Contains(Vector2 p) => p.X >= 0f && p.Y >= 0f && p.X <= SizeMeters && p.Y <= SizeMeters;

        public Vector2 Clamp(Vector2 p) =>
            new Vector2(Math.Clamp(p.X, 0f, SizeMeters), Math.Clamp(p.Y, 0f, SizeMeters));

        /// <summary>Bilinear height at a world position (clamped to the grid).</summary>
        public float HeightAt(Vector2 p)
        {
            float gx = Math.Clamp(p.X / CellMeters, 0f, Resolution - 1);
            float gy = Math.Clamp((SizeMeters - p.Y) / CellMeters, 0f, Resolution - 1);
            int x0 = Math.Min((int)gx, Resolution - 2);
            int y0 = Math.Min((int)gy, Resolution - 2);
            float fx = gx - x0, fy = gy - y0;
            int i = y0 * Resolution + x0;
            float top = _heights[i] + (_heights[i + 1] - _heights[i]) * fx;
            float bottom = _heights[i + Resolution] + (_heights[i + Resolution + 1] - _heights[i + Resolution]) * fx;
            return top + (bottom - top) * fy;
        }

        /// <summary>Surface gradient (rise per metre east, rise per metre north).</summary>
        public Vector2 Gradient(Vector2 p)
        {
            float d = CellMeters;
            float dx = HeightAt(new Vector2(p.X + d, p.Y)) - HeightAt(new Vector2(p.X - d, p.Y));
            float dy = HeightAt(new Vector2(p.X, p.Y + d)) - HeightAt(new Vector2(p.X, p.Y - d));
            return new Vector2(dx, dy) / (2f * d);
        }

        public float SlopeDegrees(Vector2 p) => (float)(Math.Atan(Gradient(p).Length()) * 180.0 / Math.PI);
    }
}
