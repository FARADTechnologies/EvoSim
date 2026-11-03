using System.Collections.Generic;
using System.Numerics;

namespace EvoSim.Core.Animals
{
    /// <summary>Remains of killed or dead animals that carnivores can feed on.</summary>
    public sealed class CarcassStore
    {
        public struct Carcass
        {
            public int Id;
            public Species Species;
            public Vector2 Position;
            public float MeatKg;
        }

        readonly List<Carcass> _items = new List<Carcass>();
        int _nextId = 1;

        public int Count => _items.Count;

        public Carcass this[int index] => _items[index];

        public void Add(Species species, Vector2 position, float meatKg)
        {
            if (meatKg <= 0f) return;
            _items.Add(new Carcass { Id = _nextId++, Species = species, Position = position, MeatKg = meatKg });
        }

        /// <summary>Takes up to <paramref name="kg"/> of meat from carcass <paramref name="index"/>.</summary>
        public float Eat(int index, float kg)
        {
            var c = _items[index];
            float eaten = kg < c.MeatKg ? kg : c.MeatKg;
            c.MeatKg -= eaten;
            _items[index] = c;
            return eaten;
        }

        /// <summary>Scavengers and decay take a share of the meat; empty carcasses are removed.</summary>
        public void Decay(float fraction, float minimumKg)
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                var c = _items[i];
                c.MeatKg -= c.MeatKg * fraction;
                if (c.MeatKg < minimumKg) _items.RemoveAt(i);
                else _items[i] = c;
            }
        }

        /// <summary>Index of the nearest carcass with meat within <paramref name="radius"/>, or -1.</summary>
        public int Nearest(Vector2 position, float radius)
        {
            int best = -1;
            float bestD2 = radius * radius;
            for (int i = 0; i < _items.Count; i++)
            {
                float d2 = Vector2.DistanceSquared(_items[i].Position, position);
                if (d2 <= bestD2)
                {
                    bestD2 = d2;
                    best = i;
                }
            }
            return best;
        }

        public float TotalMeatKg()
        {
            float sum = 0f;
            foreach (var c in _items) sum += c.MeatKg;
            return sum;
        }
    }
}
