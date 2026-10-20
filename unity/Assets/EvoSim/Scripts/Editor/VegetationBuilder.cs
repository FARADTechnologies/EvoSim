using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace EvoSim.Unity.Editor
{
    /// <summary>
    /// Turns the tree models prepared by tools/vegetation/build_trees.py into URP materials
    /// and LOD-grouped prefabs, sets up the scene's TreeField to plant the trees listed in
    /// the terrain folder's trees.json (tools/vegetation/place_trees.py), and gives the
    /// SimulationHost the folder's forage map (tools/vegetation/build_forage.py).
    /// </summary>
    public static class VegetationBuilder
    {
        const string VegetationFolder = "Assets/EvoSim/Art/Vegetation";
        const string PrefabFolder = "Assets/EvoSim/Prefabs/Vegetation";

        [Serializable]
        class Variant
        {
            public string name;
            public float height;
            public float radius;
        }

        [Serializable]
        class MaterialSpec
        {
            public string name;
            public string folder;
            public string textures;
            public bool cutout;
            public float[] tint;
            public float smoothness = 1f;
            public float[] tiling;
        }

        [Serializable]
        class DetailLayer
        {
            public string name;
            public string mesh;
            public string material;
            public string coverage;
            public float minHeight;
            public float maxHeight;
            public float minWidth;
            public float maxWidth;
            public float density;
            public bool castShadows;
        }

        [Serializable]
        class DetailManifest
        {
            public int resolution;
            public MaterialSpec[] materials;
            public DetailLayer[] layers;
        }

        [Serializable]
        class Tree
        {
            public string name;
            public float[] lodScreenHeights;
            public Variant[] variants;
            public MaterialSpec[] materials;
        }

        [Serializable]
        class TreeList
        {
            public Tree[] items;
        }

        [CliCommand("evosim_build_vegetation", "Create tree and ground-plant materials and prefabs from Art/Vegetation, plant the trees listed in <folder>/trees.json through the scene's TreeField, paint grass and shrub detail layers from <folder>/details and hand the forage map to the SimulationHost (deferred task 'vegetation').", Tags = new[] { "evosim" })]
        static object BuildCommand([CliArg("folder", "Terrain folder holding trees.json.", Required = true)] string folder)
        {
            return DeferredTask.Run("vegetation", () => Build(folder));
        }

        public static object Build(string folder)
        {
            // Models and textures are written by Python and Blender outside the editor.
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            string json = File.ReadAllText($"{VegetationFolder}/vegetation.json");
            var trees = JsonUtility.FromJson<TreeList>("{\"items\":" + json + "}").items;

            EnsureFolder(PrefabFolder);
            var prefabs = new List<GameObject>();
            foreach (var tree in trees)
            {
                string dir = $"{VegetationFolder}/{tree.name}";
                var materials = tree.materials.ToDictionary(m => m.name, m => CreateMaterial(dir, m));
                foreach (var variant in tree.variants)
                    prefabs.Add(CreatePrefab($"{dir}/{variant.name}.fbx", materials, tree.lodScreenHeights));
            }

            var terrain = UnityEngine.Object.FindFirstObjectByType<Terrain>();
            if (terrain == null) throw new InvalidOperationException("No terrain in the open scene; run evosim_build_terrain first.");
            // Trees are GameObjects now (see TreeField); drop any terrain tree instances.
            terrain.terrainData.treeInstances = Array.Empty<TreeInstance>();
            terrain.terrainData.treePrototypes = Array.Empty<TreePrototype>();

            var field = UnityEngine.Object.FindFirstObjectByType<TreeField>(FindObjectsInactive.Include);
            if (field == null) field = new GameObject("Trees").AddComponent<TreeField>();
            string placementPath = $"{folder}/trees.json";
            var placement = AssetDatabase.LoadAssetAtPath<TextAsset>(placementPath);
            if (placement == null) throw new FileNotFoundException("Tree placement not imported", placementPath);
            field.Configure(placement, terrain, prefabs.ToArray());

            var details = BuildDetails(terrain, folder);

            // The simulation grazes the forage map written next to the tree placement.
            var host = UnityEngine.Object.FindFirstObjectByType<SimulationHost>();
            var forageData = AssetDatabase.LoadAssetAtPath<TextAsset>($"{folder}/forage.bytes");
            var forageInfo = AssetDatabase.LoadAssetAtPath<TextAsset>($"{folder}/forage.json");
            if (host != null && forageData != null && forageInfo != null)
            {
                host.SetForage(forageData, forageInfo);
                EditorUtility.SetDirty(host);
            }

            EditorUtility.SetDirty(field);
            EditorUtility.SetDirty(terrain.terrainData);
            EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
            EditorSceneManager.SaveScene(terrain.gameObject.scene);
            AssetDatabase.SaveAssets();
            return new
            {
                prefabs = prefabs.Select(p => p.name).ToArray(),
                trees = field.Count,
                detailLayers = details,
                forage = host != null && forageData != null ? AssetDatabase.GetAssetPath(forageData) : "none",
            };
        }

        /// <summary>
        /// Grass and shrubs as terrain detail layers: instanced meshes Unity scatters near
        /// the camera, with coverage maps derived from the ground classes by
        /// tools/vegetation/build_details.py.
        /// </summary>
        static string[] BuildDetails(Terrain terrain, string folder)
        {
            string manifestPath = $"{VegetationFolder}/details.json";
            if (!File.Exists(manifestPath)) return Array.Empty<string>();
            var manifest = JsonUtility.FromJson<DetailManifest>(File.ReadAllText(manifestPath));
            var materials = manifest.materials.ToDictionary(m => m.name, m => CreateMaterial($"{VegetationFolder}/{m.folder}", m));

            EnsureFolder($"{PrefabFolder}/Details");
            var prototypes = new List<DetailPrototype>();
            foreach (var layer in manifest.layers)
            {
                var prefab = CreateDetailPrefab($"{VegetationFolder}/{layer.mesh}.fbx", materials[layer.material], layer.name, layer.castShadows);
                var prototype = new DetailPrototype
                {
                    prototype = prefab,
                    usePrototypeMesh = true,
                    useInstancing = true,
                    renderMode = DetailRenderMode.VertexLit,
                    minWidth = layer.minWidth,
                    maxWidth = layer.maxWidth,
                    minHeight = layer.minHeight,
                    maxHeight = layer.maxHeight,
                    noiseSpread = 0.2f,
                    density = layer.density,
                    alignToGround = 0.6f,
                    positionJitter = 1f,
                };
                if (!prototype.Validate(out string error)) throw new InvalidOperationException($"{layer.name}: {error}");
                prototypes.Add(prototype);
            }

            var data = terrain.terrainData;
            data.SetDetailScatterMode(DetailScatterMode.CoverageMode);
            // Smaller patches (78 m) let Unity cull grass closer to the detail distance.
            data.SetDetailResolution(manifest.resolution, 16);
            data.detailPrototypes = prototypes.ToArray();
            for (int i = 0; i < manifest.layers.Length; i++)
            {
                var tex = new Texture2D(2, 2, TextureFormat.R8, false, true);
                tex.LoadImage(File.ReadAllBytes($"{folder}/{manifest.layers[i].coverage}"));
                if (tex.width != manifest.resolution) throw new InvalidOperationException($"{manifest.layers[i].coverage} is {tex.width} px, expected {manifest.resolution}.");
                var px = tex.GetPixels32();
                int n = manifest.resolution;
                var map = new int[n, n];
                // LoadImage puts the PNG's bottom (south) row first, matching Unity's detail rows.
                for (int row = 0; row < n; row++)
                for (int col = 0; col < n; col++)
                    map[row, col] = px[row * n + col].r;
                data.SetDetailLayer(0, 0, i, map);
                UnityEngine.Object.DestroyImmediate(tex);
            }
            // Details are close-range dressing; farther out the terrain texture carries the ground.
            terrain.detailObjectDistance = 80f;
            terrain.detailObjectDensity = 1f;
            return manifest.layers.Select(l => l.name).ToArray();
        }

        static GameObject CreateDetailPrefab(string fbx, Material material, string name, bool castShadows)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
            if (importer == null) throw new FileNotFoundException("Model not imported yet", fbx);
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();

            var mesh = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Mesh>().First();
            var go = new GameObject(name);
            try
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                return PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabFolder}/Details/{name}.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        static Material CreateMaterial(string dir, MaterialSpec spec)
        {
            string texDir = dir;
            string albedo = FirstExisting($"{texDir}/{spec.textures}_albedo.png", $"{texDir}/{spec.textures}_albedo.jpg");
            string normal = FirstExisting($"{texDir}/{spec.textures}_normal.png", $"{texDir}/{spec.textures}_normal.jpg");
            string mask = FirstExisting($"{texDir}/{spec.textures}_mask.png");

            ConfigureTexture(albedo, i =>
            {
                i.sRGBTexture = true;
                i.alphaIsTransparency = spec.cutout;
                // Keeps thin needles from thinning out in the smaller mip levels.
                i.mipMapsPreserveCoverage = spec.cutout;
                i.alphaTestReferenceValue = 0.5f;
            });
            if (normal != null) ConfigureTexture(normal, i => { i.textureType = TextureImporterType.NormalMap; });
            if (mask != null) ConfigureTexture(mask, i => { i.sRGBTexture = false; });

            EnsureFolder($"{dir}/Materials");
            string path = $"{dir}/Materials/{spec.name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(albedo));
            // URP Lit applies the base map's scale to the normal and mask maps too.
            var tiling = spec.tiling != null && spec.tiling.Length == 2 ? new Vector2(spec.tiling[0], spec.tiling[1]) : Vector2.one;
            mat.SetTextureScale("_BaseMap", tiling);
            var tint = spec.tint != null && spec.tint.Length == 3 ? new Color(spec.tint[0], spec.tint[1], spec.tint[2]) : Color.white;
            mat.SetColor("_BaseColor", tint);
            SetMap(mat, "_BumpMap", "_NORMALMAP", normal);
            SetMap(mat, "_MetallicGlossMap", "_METALLICSPECGLOSSMAP", mask);
            SetMap(mat, "_OcclusionMap", "_OCCLUSIONMAP", mask);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", mask != null ? spec.smoothness : 0.1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);

            mat.SetFloat("_AlphaClip", spec.cutout ? 1f : 0f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.SetFloat("_Cull", spec.cutout ? (float)CullMode.Off : (float)CullMode.Back);
            mat.SetKeyword(new LocalKeyword(mat.shader, "_ALPHATEST_ON"), spec.cutout);
            mat.SetOverrideTag("RenderType", spec.cutout ? "TransparentCutout" : "Opaque");
            mat.renderQueue = spec.cutout ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            mat.doubleSidedGI = spec.cutout;
            // Terrain trees are drawn instanced when their materials allow it.
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void SetMap(Material mat, string property, string keyword, string texturePath)
        {
            var tex = texturePath != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath) : null;
            mat.SetTexture(property, tex);
            mat.SetKeyword(new LocalKeyword(mat.shader, keyword), tex != null);
        }

        static GameObject CreatePrefab(string fbx, Dictionary<string, Material> materials, float[] screenHeights)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
            if (importer == null) throw new FileNotFoundException("Model not imported yet", fbx);
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            foreach (var pair in materials)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
            importer.SaveAndReimport();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                var group = instance.GetComponent<LODGroup>();
                if (group == null) throw new InvalidOperationException($"{fbx} has no _LOD0/_LOD1/_LOD2 children.");
                var lods = group.GetLODs();
                for (int i = 0; i < lods.Length && i < screenHeights.Length; i++)
                    lods[i].screenRelativeTransitionHeight = screenHeights[i];
                // Dithered cross-fade over the last quarter of each LOD's range. Animated
                // cross-fading would take the trees off the GPU Resident Drawer.
                for (int i = 0; i < lods.Length; i++)
                    lods[i].fadeTransitionWidth = 0.25f;
                // Crossed billboard quads would shade each other in blotches; they still
                // cast shadows on the ground.
                foreach (var r in lods[lods.Length - 1].renderers)
                    r.receiveShadows = false;
                group.fadeMode = LODFadeMode.CrossFade;
                group.animateCrossFading = false;
                group.SetLODs(lods);
                group.RecalculateBounds();

                string path = $"{PrefabFolder}/{model.name}.prefab";
                return PrefabUtility.SaveAsPrefabAsset(instance, path);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        static void ConfigureTexture(string path, Action<TextureImporter> apply)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer == null) throw new FileNotFoundException("Texture not imported yet", path);
            importer.maxTextureSize = 1024;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 2;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            apply(importer);
            importer.SaveAndReimport();
        }

        static string FirstExisting(params string[] paths) => paths.FirstOrDefault(File.Exists);

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
