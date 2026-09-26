using System;
using System.Collections.Generic;
using System.Numerics;

namespace EvoSim.Core.Spatial
{
    /// <summary>
    /// Uniform grid rebuilt every tick with a counting sort. Queries visit cells and
    /// items in a fixed order, so results are deterministic.
    /// </summary>
    public sealed class SpatialGrid
    {
        readonly float _cellSize;
        readonly int _cellsPerSide;
        readonly int[] _cellStart;
        int[] _items = new int[0];
        int[] _cellOf = new int[0];
        Vector2[] _positions = new Vector2[0];

        public SpatialGrid(float worldSize, float cellSize)
        {
            _cellSize = cellSize;
            _cellsPerSide = Math.Max(1, (int)Math.Ceiling(worldSize / cellSize));
            _cellStart = new int[_cellsPerSide * _cellsPerSide + 1];
        }

        int CellCoord(float v) => Math.Clamp((int)(v / _cellSize), 0, _cellsPerSide - 1);

        public void Build(Vector2[] positions, int count)
        {
            if (_items.Length < count)
            {
                _items = new int[count];
                _cellOf = new int[count];
            }
            _positions = positions;
            Array.Clear(_cellStart, 0, _cellStart.Length);
            for (int i = 0; i < count; i++)
            {
                int c = CellCoord(positions[i].Y) * _cellsPerSide + CellCoord(positions[i].X);
                _cellOf[i] = c;
                _cellStart[c + 1]++;
            }
            for (int c = 0; c < _cellsPerSide * _cellsPerSide; c++) _cellStart[c + 1] += _cellStart[c];
            var cursor = (int[])_cellStart.Clone();
            for (int i = 0; i < count; i++) _items[cursor[_cellOf[i]]++] = i;
        }

        /// <summary>Adds the indices within <paramref name="radius"/> of <paramref name="center"/> to results.</summary>
        public void Query(Vector2 center, float radius, List<int> results)
        {
            int x0 = CellCoord(center.X - radius), x1 = CellCoord(center.X + radius);
            int y0 = CellCoord(center.Y - radius), y1 = CellCoord(center.Y + radius);
            float r2 = radius * radius;
            for (int cy = y0; cy <= y1; cy++)
            for (int cx = x0; cx <= x1; cx++)
            {
                int c = cy * _cellsPerSide + cx;
                for (int k = _cellStart[c]; k < _cellStart[c + 1]; k++)
                {
                    int i = _items[k];
                    if (Vector2.DistanceSquared(_positions[i], center) <= r2) results.Add(i);
                }
            }
        }
    }
}
