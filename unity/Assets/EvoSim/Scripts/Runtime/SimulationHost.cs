using EvoSim.Core;
using EvoSim.Core.Environment;
using UnityEngine;

namespace EvoSim.Unity
{
    /// <summary>
    /// Owns the simulation world and advances it in fixed ticks, independent of the
    /// frame rate. Views read <see cref="World"/> and interpolate with <see cref="Alpha"/>.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class SimulationHost : MonoBehaviour
    {
        [SerializeField] ulong seed = 1;
        [SerializeField] int initialElk = 60;
        [SerializeField] int initialWolves = 6;

        [Tooltip("Simulated seconds per real second.")]
        [SerializeField, Range(0f, 200f)] float timeScale = 1f;

        [Tooltip("Upper bound on ticks per frame so a slow frame cannot stall the editor.")]
        [SerializeField] int maxTicksPerFrame = 400;

        [Tooltip("Terrain whose heights the simulation uses. Without one a flat 5 km map is used.")]
        [SerializeField] Terrain terrain;

        double _accumulator;

        public World World { get; private set; }

        /// <summary>Fraction of a tick elapsed since the last step, for interpolating views.</summary>
        public float Alpha { get; private set; }

        public float TimeScale
        {
            get => timeScale;
            set => timeScale = Mathf.Max(0f, value);
        }

        void Awake()
        {
            var config = new SimConfig { Seed = seed, InitialElk = initialElk, InitialWolves = initialWolves };
            World = new World(config, terrain != null ? HeightFieldFrom(terrain) : HeightField.Flat(5000f));
            World.Populate();
        }

        void Update()
        {
            float tick = World.Config.TickSeconds;
            _accumulator += Time.deltaTime * timeScale;
            int steps = 0;
            while (_accumulator >= tick && steps < maxTicksPerFrame)
            {
                World.Step();
                _accumulator -= tick;
                steps++;
            }
            if (steps == maxTicksPerFrame) _accumulator = 0;
            Alpha = (float)(_accumulator / tick);
        }

        /// <summary>
        /// Converts a Unity terrain to the core's height field. Unity stores row 0 at the
        /// south edge; the core expects row 0 at the north edge.
        /// </summary>
        public static HeightField HeightFieldFrom(Terrain t)
        {
            var data = t.terrainData;
            int n = data.heightmapResolution;
            float[,] h = data.GetHeights(0, 0, n, n);
            var northFirst = new float[n * n];
            float baseY = t.transform.position.y;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                northFirst[(n - 1 - row) * n + col] = baseY + h[row, col] * data.size.y;
            return new HeightField(northFirst, n, data.size.x);
        }
    }
}
