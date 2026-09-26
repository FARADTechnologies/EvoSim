using System;
using System.IO;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace EvoSim.Unity.Editor
{
    /// <summary>
    /// Builds a Unity terrain from the heightmap written by tools/terrain/build_terrain.py
    /// (height.r16 + terrain.json) and places it in the open scene.
    /// </summary>
    public static class TerrainBuilder
    {
        public const string DefaultFolder = "Assets/EvoSim/Terrain/LamarValley";

        [Serializable]
        class TerrainMeta
        {
            public string name;
            public int resolution;
            public float sizeMeters;
            public float cellMeters;
            public float minHeight;
            public float maxHeight;
        }

        [MenuItem("EvoSim/Build Lamar Valley Terrain")]
        static void BuildFromMenu() => Build(DefaultFolder);

        [CliCommand("evosim_build_terrain", "Build (or rebuild) the Unity terrain of a study area from its height.r16 and terrain.json, place it in the open scene and connect it to the SimulationHost.", Tags = new[] { "evosim" })]
        static object BuildCommand([CliArg("folder", "Folder holding height.r16 and terrain.json.", Required = true)] string folder)
        {
            return DeferredTask.Run("terrain", () =>
            {
                var terrain = Build(folder);
                var data = terrain.terrainData;
                return new
                {
                    terrain = terrain.name,
                    dataAsset = AssetDatabase.GetAssetPath(data),
                    resolution = data.heightmapResolution,
                    size = new[] { data.size.x, data.size.y, data.size.z },
                };
            });
        }

        public static Terrain Build(string folder)
        {
            var meta = JsonUtility.FromJson<TerrainMeta>(File.ReadAllText(Path.Combine(folder, "terrain.json")));
            byte[] raw = File.ReadAllBytes(Path.Combine(folder, "height.r16"));
            int n = meta.resolution;
            if (raw.Length != n * n * 2)
                throw new InvalidOperationException($"height.r16 holds {raw.Length} bytes, expected {n * n * 2} for {n}x{n}.");

            // RAW row 0 is the north edge; Unity's heightmap row 0 is the south edge (z = 0).
            var heights = new float[n, n];
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
            {
                int i = 2 * (row * n + col);
                heights[n - 1 - row, col] = (raw[i] | (raw[i + 1] << 8)) / 65535f;
            }

            string dataPath = $"{folder}/{Path.GetFileName(folder)}.asset";
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(dataPath);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, dataPath);
            }
            data.heightmapResolution = n;
            data.size = new Vector3(meta.sizeMeters, meta.maxHeight - meta.minHeight, meta.sizeMeters);
            data.SetHeights(0, 0, heights);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            var terrain = UnityEngine.Object.FindFirstObjectByType<Terrain>();
            if (terrain == null)
            {
                var go = Terrain.CreateTerrainGameObject(data);
                go.name = string.IsNullOrEmpty(meta.name) ? "Terrain" : meta.name;
                terrain = go.GetComponent<Terrain>();
            }
            terrain.terrainData = data;
            var collider = terrain.GetComponent<TerrainCollider>();
            if (collider != null) collider.terrainData = data;

            // Heights are stored relative to the lowest point of the study area; the
            // absolute elevation offset stays in terrain.json.
            terrain.transform.position = Vector3.zero;
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 1500f;
            terrain.drawInstanced = true;

            var host = UnityEngine.Object.FindFirstObjectByType<SimulationHost>();
            if (host != null)
            {
                var so = new SerializedObject(host);
                so.FindProperty("terrain").objectReferenceValue = terrain;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
            return terrain;
        }
    }
}
