using System;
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
    /// Puts the rivers, creeks and ponds from tools/water/build_water.py into the scene:
    /// rebuilds the terrain from the carved heightmap, places the water surface mesh with a
    /// transparent URP material, and gives the SimulationHost the distance-to-water map.
    /// </summary>
    public static class WaterBuilder
    {
        const string ArtFolder = "Assets/EvoSim/Art/Water";

        [CliCommand("evosim_build_water", "Rebuild the terrain from the carved heightmap in <folder>, place its water_surface.obj with a URP water material, and hand water.bytes to the SimulationHost (deferred task 'water').", Tags = new[] { "evosim" })]
        static object BuildCommand([CliArg("folder", "Terrain folder holding height.r16, water_surface.obj and water.bytes.", Required = true)] string folder)
        {
            return DeferredTask.Run("water", () => Build(folder));
        }

        public static object Build(string folder)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var terrain = TerrainBuilder.Build(folder);

            string objPath = $"{folder}/water_surface.obj";
            var importer = (ModelImporter)AssetImporter.GetAtPath(objPath);
            if (importer == null) throw new FileNotFoundException("Water surface not imported", objPath);
            importer.globalScale = 1f;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.indexFormat = ModelImporterIndexFormat.UInt32;
            importer.addCollider = false;
            importer.isReadable = false;
            importer.SaveAndReimport();
            var mesh = AssetDatabase.LoadAllAssetsAtPath(objPath).OfType<Mesh>().First();

            var go = GameObject.Find("Water");
            if (go == null) go = new GameObject("Water");
            go.transform.SetPositionAndRotation(terrain.transform.position, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            // TryGetComponent rather than ??, which does not see Unity's destroyed-object null.
            if (!go.TryGetComponent(out MeshFilter filter)) filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            if (!go.TryGetComponent(out MeshRenderer renderer)) renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = WaterMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;

            var host = UnityEngine.Object.FindFirstObjectByType<SimulationHost>();
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>($"{folder}/water.bytes");
            var info = AssetDatabase.LoadAssetAtPath<TextAsset>($"{folder}/water.json");
            if (host != null && data != null && info != null)
            {
                host.SetWater(data, info);
                EditorUtility.SetDirty(host);
            }

            EditorSceneManager.MarkSceneDirty(go.scene);
            EditorSceneManager.SaveScene(go.scene);
            AssetDatabase.SaveAssets();
            return new
            {
                vertices = mesh.vertexCount,
                bounds = new[] { mesh.bounds.min.x, mesh.bounds.min.y, mesh.bounds.min.z, mesh.bounds.max.x, mesh.bounds.max.y, mesh.bounds.max.z },
                waterMap = data != null ? AssetDatabase.GetAssetPath(data) : "none",
            };
        }

        /// <summary>
        /// Transparent URP Lit: a dark, slightly green tint over the carved bed, high
        /// smoothness so the sky reflects at grazing angles, and tiled ripple normals.
        /// </summary>
        static Material WaterMaterial()
        {
            string normalPath = $"{ArtFolder}/water_normal.png";
            var normalImporter = (TextureImporter)AssetImporter.GetAtPath(normalPath);
            if (normalImporter == null) throw new FileNotFoundException("Water normal map not imported", normalPath);
            normalImporter.textureType = TextureImporterType.NormalMap;
            normalImporter.wrapMode = TextureWrapMode.Repeat;
            normalImporter.anisoLevel = 4;
            normalImporter.SaveAndReimport();

            string path = $"{ArtFolder}/Water.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", new Color(0.05f, 0.09f, 0.08f, 0.72f));
            mat.SetFloat("_Smoothness", 0.93f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            mat.SetFloat("_BumpScale", 0.35f);
            mat.EnableKeyword("_NORMALMAP");
            // Mesh UVs are metres / 8 (build_water.py); ripples about 3 m across.
            mat.SetTextureScale("_BaseMap", new Vector2(2.5f, 2.5f));

            mat.SetFloat("_Surface", 1f);   // transparent
            mat.SetFloat("_Blend", 0f);     // alpha
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", (float)CullMode.Back);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
