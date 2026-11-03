using System;
using System.Collections.Generic;
using EvoSim.Core;
using EvoSim.Core.Animals;
using EvoSim.Core.Brains;
using UnityEngine;

namespace EvoSim.Unity
{
    /// <summary>
    /// Draws the simulation's animals: one pooled instance per living animal, placed on the
    /// terrain between simulation ticks, aligned to the slope and scaled to its mass.
    /// Each species has a male and a female prefab with an <see cref="AnimalAnimator"/>,
    /// which plays the clip matching what the animal is doing. Views only read the core.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class AnimalViews : MonoBehaviour
    {
        [Serializable]
        public sealed class SpeciesPrefabs
        {
            public GameObject male;
            public GameObject female;
            [Tooltip("Mass (kg) at which the prefab is drawn at its authored size.")]
            public float referenceMassKg = 250f;
            [Tooltip("Size of the prefab relative to that mass, set when the model is prepared.")]
            public float prefabScale = 1f;
        }

        [SerializeField] SimulationHost host;
        [SerializeField] Terrain terrain;
        [SerializeField] SpeciesPrefabs elk = new SpeciesPrefabs();
        [SerializeField] SpeciesPrefabs wolf = new SpeciesPrefabs { referenceMassKg = 47f };

        sealed class View
        {
            public Transform Transform;
            public AnimalAnimator Animator;
            public Vector3 Previous;
            public Vector3 Target;
            public Quaternion Rotation;
            public long Seen;
        }

        readonly Dictionary<int, View> _views = new Dictionary<int, View>();
        readonly Stack<View>[] _pool = { new Stack<View>(), new Stack<View>(), new Stack<View>(), new Stack<View>() };
        readonly List<int> _gone = new List<int>();
        long _frame;

        public void Configure(SimulationHost simulation, Terrain ground, SpeciesPrefabs elkPrefabs, SpeciesPrefabs wolfPrefabs)
        {
            host = simulation;
            terrain = ground;
            elk = elkPrefabs;
            wolf = wolfPrefabs;
        }

        /// <summary>The world position an animal is drawn at, or false when it is not alive.</summary>
        public bool TryGetPosition(int id, out Vector3 position)
        {
            if (_views.TryGetValue(id, out var v))
            {
                position = v.Transform.position;
                return true;
            }
            position = default;
            return false;
        }

        void LateUpdate()
        {
            if (host == null || host.World == null) return;
            var world = host.World;
            var a = world.Animals;
            _frame++;

            for (int i = 0; i < a.Count; i++)
            {
                if (!a.IsAlive(i)) continue;
                int id = a.Id[i];
                if (!_views.TryGetValue(id, out var v))
                {
                    v = Spawn(a.Species[i], a.Sex[i]);
                    if (v == null) continue;
                    _views[id] = v;
                    v.Previous = v.Target = Ground(a.Position[i]);
                    v.Rotation = Quaternion.Euler(0f, 90f - a.Heading[i] * Mathf.Rad2Deg, 0f);
                }
                v.Seen = _frame;
                Place(world, i, v);
            }

            _gone.Clear();
            foreach (var pair in _views)
                if (pair.Value.Seen != _frame) _gone.Add(pair.Key);
            foreach (int id in _gone)
                Retire(id);
        }

        void Place(World world, int i, View v)
        {
            var a = world.Animals;
            var pos = Ground(a.Position[i]);
            var velocity = a.Velocity[i];
            float speed = velocity.Length();

            // Smooth over the tick and the frame so fast time scales do not jitter.
            v.Transform.position = Vector3.Lerp(v.Transform.position, pos, 1f - Mathf.Exp(-20f * Time.deltaTime));

            // Face where the animal is going, tilted to the slope under it.
            if (speed > 0.05f)
            {
                var forward = new Vector3(velocity.X, 0f, velocity.Y) / speed;
                v.Rotation = Quaternion.LookRotation(forward, Vector3.up);
            }
            var normal = terrain != null
                ? terrain.terrainData.GetInterpolatedNormal(a.Position[i].X / terrain.terrainData.size.x, a.Position[i].Y / terrain.terrainData.size.z)
                : Vector3.up;
            var tilted = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, normal, 0.7f)) * v.Rotation;
            v.Transform.rotation = Quaternion.Slerp(v.Transform.rotation, tilted, 1f - Mathf.Exp(-8f * Time.deltaTime));

            var prefabs = a.Species[i] == Species.Wolf ? wolf : elk;
            float scale = prefabs.prefabScale * Mathf.Pow(a.MassKg[i] / Mathf.Max(prefabs.referenceMassKg, 1f), 1f / 3f);
            v.Transform.localScale = Vector3.one * scale;

            if (v.Animator != null)
                v.Animator.Show(a.Intent[i].Activity, speed, world.Profile(a.Species[i]).WalkSpeed, host.TimeScale);
        }

        Vector3 Ground(System.Numerics.Vector2 p)
        {
            var world = new Vector3(p.X, 0f, p.Y);
            if (terrain != null) world.y = terrain.SampleHeight(world) + terrain.transform.position.y;
            return world;
        }

        static int PoolIndex(Species species, Sex sex) => (int)species * 2 + (int)sex;

        View Spawn(Species species, Sex sex)
        {
            var pool = _pool[PoolIndex(species, sex)];
            if (pool.Count > 0)
            {
                var pooled = pool.Pop();
                pooled.Transform.gameObject.SetActive(true);
                return pooled;
            }
            var prefabs = species == Species.Wolf ? wolf : elk;
            var prefab = sex == Sex.Male ? prefabs.male : prefabs.female;
            if (prefab == null) prefab = prefabs.male != null ? prefabs.male : prefabs.female;
            if (prefab == null) return null;
            var go = Instantiate(prefab, transform);
            go.name = $"{species} {sex}";
            go.hideFlags = HideFlags.DontSave;
            return new View { Transform = go.transform, Animator = go.GetComponent<AnimalAnimator>() };
        }

        void Retire(int id)
        {
            var v = _views[id];
            _views.Remove(id);
            // The species and sex of a dead animal are gone from the core; read them back from the name.
            var parts = v.Transform.name.Split(' ');
            if (parts.Length == 2 && Enum.TryParse(parts[0], out Species species) && Enum.TryParse(parts[1], out Sex sex))
            {
                v.Transform.gameObject.SetActive(false);
                _pool[PoolIndex(species, sex)].Push(v);
            }
            else
            {
                Destroy(v.Transform.gameObject);
            }
        }
    }
}
