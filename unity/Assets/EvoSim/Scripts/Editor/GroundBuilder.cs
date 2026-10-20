using System;
using System.IO;
using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace EvoSim.Unity.Editor
{
    /// <summary>
    /// Paints the terrain with real ground cover: creates terrain layers from the Poly Haven
    /// textures listed in ground_textures.json and applies the splat weights derived from
    /// NAIP imagery by tools/imagery/build_landcover.py.
    /// </summary>
    public static class GroundBuilder
    {
        const string GroundFolder = "Assets/EvoSim/Art/Ground";
        const float GroundSmoothnessScale = 0.25f;

        [Serializable]
        class Record
        {
            public string layer;
            public string asset;
            public string name;
            public float tileMeters;
            public float[] tint;
        }

        [Serializable]
        class RecordList
        {
            public Record[] items;
        }

        [CliCommand("evosim_build_ground", "Create terrain layers from Art/Ground and paint the terrain with the NAIP-derived splat maps in the given terrain folder (deferred task 'ground').", Tags = new[] { "evosim" })]
        static object BuildCommand([CliArg("folder", "Terrain folder holding splat_0.png / splat_1.png.", Required = true)] string folder)
        {
            return DeferredTask.Run("ground", () => Build(folder));
        }

        public static object Build(string folder)
        {
            // Textures and splat maps are written by Python tools outside the editor.
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            string json = File.ReadAllText($"{GroundFolder}/ground_textures.json");
            var records = JsonUtility.FromJson<RecordList>("{\"items\":" + json + "}").items;
            var layers = records.Select(CreateLayer).ToArray();

            var terrain = UnityEngine.Object.FindFirstObjectByType<Terrain>();
            if (terrain == null) throw new InvalidOperationException("No terrain in the open scene; run evosim_build_terrain first.");
            var data = terrain.terrainData;
            data.terrainLayers = layers;

            var splats = Directory.GetFiles(folder, "splat_*.png").OrderBy(p => p).Select(LoadPng).ToArray();
            int res = splats[0].width;
            data.alphamapResolution = res;
            var maps = new float[res, res, layers.Length];
            for (int s = 0; s < splats.Length; s++)
            {
                var px = splats[s].GetPixels32();
                for (int row = 0; row < res; row++)
                for (int col = 0; col < res; col++)
                {
                    // LoadImage puts the PNG's bottom row first, which is the south edge,
                    // matching Unity's alphamap layout.
                    var c = px[row * res + col];
                    byte[] w = { c.r, c.g, c.b, c.a };
                    for (int k = 0; k < 4 && s * 4 + k < layers.Length; k++)
                        maps[row, col, s * 4 + k] = w[k] / 255f;
                }
                UnityEngine.Object.DestroyImmediate(splats[s]);
            }
            data.SetAlphamaps(0, 0, maps);
            EditorUtility.SetDirty(data);
            EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
            AssetDatabase.SaveAssets();

            return new
            {
                layers = records.Select(r => r.layer + " = " + r.name).ToArray(),
                alphamapResolution = res,
            };
        }

        static TerrainLayer CreateLayer(Record r)
        {
            string dir = $"{GroundFolder}/{r.asset}";
            Configure($"{dir}/albedo.jpg", i => { i.sRGBTexture = true; });
            Configure($"{dir}/normal.jpg", i => { i.textureType = TextureImporterType.NormalMap; });
            Configure($"{dir}/mask.png", i => { i.sRGBTexture = false; });

            string path = $"{dir}/{r.asset}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }
            // The object name must match the file name, or Unity warns on every import.
            layer.name = r.asset;
            layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/albedo.jpg");
            layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/normal.jpg");
            layer.maskMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/mask.png");
            layer.tileSize = new Vector2(r.tileMeters, r.tileMeters);
            layer.normalScale = 1f;
            // Keep the photographed smoothness pattern but scale it down: seen at a grazing
            // angle, as most of the valley floor is, even moderate smoothness reflected the
            // bright sky and washed the meadows out to a pale sand colour.
            layer.maskMapRemapMin = Vector4.zero;
            layer.maskMapRemapMax = new Vector4(1f, 1f, 1f, GroundSmoothnessScale);
            var t = r.tint != null && r.tint.Length == 3 ? r.tint : new[] { 1f, 1f, 1f };
            layer.diffuseRemapMin = Vector4.zero;
            layer.diffuseRemapMax = new Vector4(t[0], t[1], t[2], 1f);
            EditorUtility.SetDirty(layer);
            return layer;
        }

        static void Configure(string path, Action<TextureImporter> apply)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer == null) throw new FileNotFoundException("Texture not imported yet", path);
            importer.maxTextureSize = 2048;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            apply(importer);
            importer.SaveAndReimport();
        }

        static Texture2D LoadPng(string path)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            tex.LoadImage(File.ReadAllBytes(path));
            return tex;
        }
    }
}
