using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EvoSim.Unity.Editor
{
    /// <summary>
    /// Sets up sky, sun, ambient light, fog and post-processing for the open scene from an
    /// HDRI, so the look can be rebuilt from the same inputs instead of by hand.
    /// </summary>
    public static class EnvironmentSetup
    {
        const string SkyFolder = "Assets/EvoSim/Art/Sky";
        const string SettingsFolder = "Assets/EvoSim/Settings";

        [CliCommand("evosim_setup_environment", "Configure sky, sun, ambient light, fog and post-processing of the open scene from an equirectangular HDRI. The sun angles come from tools/sky/sun_direction.py.", Tags = new[] { "evosim" })]
        static object Setup(
            [CliArg("hdri", "Project path of the equirectangular .hdr/.exr sky.", Required = true)] string hdri,
            [CliArg("sun_azimuth", "Sun azimuth in the HDRI, degrees from the image centre (sun_direction.py).", Required = true)] float sunAzimuth,
            [CliArg("sun_elevation", "Sun elevation in the HDRI, degrees above the horizon.", Required = true)] float sunElevation,
            [CliArg("sky_rotation", "Rotation applied to the sky, degrees; the sun follows it.")] float skyRotation = 0f,
            [CliArg("exposure", "Sky exposure.")] float exposure = 1f)
        {
            return DeferredTask.Run("environment", () => Apply(hdri, sunAzimuth, sunElevation, skyRotation, exposure));
        }

        public static object Apply(string hdri, float sunAzimuth, float sunElevation, float skyRotation, float exposure)
        {
            var cubemap = ImportSky(hdri);
            var skyMaterial = SkyMaterial(cubemap, exposure, skyRotation);

            RenderSettings.skybox = skyMaterial;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.defaultReflectionResolution = 256;

            // Distance haze: under a tenth of the light is lost over the 5 km study area.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.00006f;
            RenderSettings.fogColor = new Color(0.66f, 0.72f, 0.80f);

            var sun = SetupSun(sunAzimuth + skyRotation, sunElevation);
            RenderSettings.sun = sun;

            // The equirectangular-to-cubemap convention is easy to get wrong, so the sun is
            // aimed at the brightest direction of the sky as Unity actually renders it.
            var measured = BrightestSkyDirection();
            sun.transform.rotation = Quaternion.LookRotation(-measured);

            ConfigurePipeline();
            var profile = PostProcessingProfile();
            var volume = Object.FindObjectsByType<Volume>(FindObjectsSortMode.None).FirstOrDefault(v => v.isGlobal);
            if (volume == null) volume = new GameObject("Global Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            var cam = Camera.main;
            if (cam != null)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
                cam.clearFlags = CameraClearFlags.Skybox;
            }

            DynamicGI.UpdateEnvironment();
            BakeEnvironmentLighting();
            EditorSceneManager.MarkSceneDirty(sun.gameObject.scene);
            EditorSceneManager.SaveScene(sun.gameObject.scene);
            AssetDatabase.SaveAssets();

            return new
            {
                sky = AssetDatabase.GetAssetPath(skyMaterial),
                sunEuler = new[] { sun.transform.eulerAngles.x, sun.transform.eulerAngles.y, sun.transform.eulerAngles.z },
                sunElevationMeasured = Mathf.Asin(Mathf.Clamp(-sun.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg,
                profile = AssetDatabase.GetAssetPath(profile),
            };
        }

        /// <summary>
        /// Stores the sky's ambient light and reflections with the scene. Without baked
        /// lighting data Unity falls back to a default, much darker ambient probe whenever
        /// the scene is reloaded (entering play mode, reopening it), which darkened the valley
        /// by about a third. Nothing else is baked: the sun stays fully real-time.
        /// </summary>
        static void BakeEnvironmentLighting()
        {
            if (!Lightmapping.TryGetLightingSettings(out var settings) || settings == null)
            {
                settings = new LightingSettings { name = "LamarValleyLighting" };
                AssetDatabase.CreateAsset(settings, $"{SettingsFolder}/LamarValleyLighting.lighting");
                Lightmapping.lightingSettings = settings;
            }
            settings.bakedGI = false;
            settings.realtimeGI = false;
            settings.autoGenerate = false;
            EditorUtility.SetDirty(settings);
            Lightmapping.Bake();
        }

        static Cubemap ImportSky(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureShape = TextureImporterShape.TextureCube;
            importer.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            importer.sRGBTexture = false;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        }

        static Material SkyMaterial(Cubemap cubemap, float exposure, float rotation)
        {
            string path = $"{SkyFolder}/Sky.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Skybox/Cubemap"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_Tex", cubemap);
            mat.SetFloat("_Exposure", exposure);
            mat.SetFloat("_Rotation", rotation);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Points the directional light away from the sun. Measured on 2026-09-27: with a
        /// cylindrical cubemap the sun at azimuth a (from sun_direction.py) lies at yaw
        /// 180° + a, so the light yaw is a away from the -Z axis. Setup then refines the
        /// direction from the rendered sky.
        /// </summary>
        static Light SetupSun(float azimuth, float elevation)
        {
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            if (sun == null) sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.name = "Sun";
            sun.transform.rotation = Quaternion.Euler(elevation, 180f + azimuth, 0f);
            sun.intensity = 1.4f;
            sun.useColorTemperature = true;
            sun.colorTemperature = 5600f;
            sun.color = Color.white;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.9f;
            return sun;
        }

        /// <summary>
        /// Renders the sky in six 90° views from high above the terrain and returns the
        /// direction of the brightest pixel.
        /// </summary>
        public static Vector3 BrightestSkyDirection(int size = 256)
        {
            var go = new GameObject("SkyProbe") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.cullingMask = 0;
            cam.fieldOfView = 90f;
            cam.aspect = 1f;
            cam.transform.position = new Vector3(0f, 10000f, 0f);
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBFloat);
            cam.targetTexture = rt;
            var tex = new Texture2D(size, size, TextureFormat.RGBAFloat, false);

            Vector3[] forwards = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left, Vector3.up };
            float best = -1f;
            Vector3 bestDir = Vector3.up;
            try
            {
                foreach (var f in forwards)
                {
                    cam.transform.rotation = Quaternion.LookRotation(f, f == Vector3.up ? Vector3.forward : Vector3.up);
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    tex.Apply();
                    var px = tex.GetPixels();
                    for (int i = 0; i < px.Length; i++)
                    {
                        float lum = 0.2126f * px[i].r + 0.7152f * px[i].g + 0.0722f * px[i].b;
                        if (lum <= best) continue;
                        best = lum;
                        var ray = cam.ViewportPointToRay(new Vector3(((i % size) + 0.5f) / size, ((i / size) + 0.5f) / size, 0f));
                        bestDir = ray.direction;
                    }
                }
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = null;
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(go);
            }
            return bestDir.normalized;
        }

        static void ConfigurePipeline()
        {
            var urp = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return;
            urp.supportsHDR = true;
            urp.shadowDistance = 1200f;
            urp.shadowCascadeCount = 4;
            urp.cascade4Split = new Vector3(0.04f, 0.12f, 0.35f);
            EditorUtility.SetDirty(urp);

            foreach (var rendererData in RendererDatas(urp))
            {
                if (rendererData.rendererFeatures.Any(f => f is ScreenSpaceAmbientOcclusion)) continue;
                var ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ssao.name = "ScreenSpaceAmbientOcclusion";
                AssetDatabase.AddObjectToAsset(ssao, rendererData);
                rendererData.rendererFeatures.Add(ssao);
                rendererData.SetDirty();
                EditorUtility.SetDirty(rendererData);
            }
        }

        static ScriptableRendererData[] RendererDatas(UniversalRenderPipelineAsset urp)
        {
            var so = new SerializedObject(urp);
            var list = so.FindProperty("m_RendererDataList");
            var result = new ScriptableRendererData[list.arraySize];
            for (int i = 0; i < list.arraySize; i++)
                result[i] = list.GetArrayElementAtIndex(i).objectReferenceValue as ScriptableRendererData;
            return result.Where(r => r != null).ToArray();
        }

        static VolumeProfile PostProcessingProfile()
        {
            if (!AssetDatabase.IsValidFolder(SettingsFolder)) AssetDatabase.CreateFolder("Assets/EvoSim", "Settings");
            string path = $"{SettingsFolder}/LamarValleyPostProcessing.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }

            var tonemapping = Override<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);

            var color = Override<ColorAdjustments>(profile);
            color.postExposure.Override(-0.35f);
            color.contrast.Override(8f);
            color.saturation.Override(6f);

            var bloom = Override<Bloom>(profile);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.25f);
            bloom.scatter.Override(0.6f);

            var vignette = Override<Vignette>(profile);
            vignette.intensity.Override(0.16f);
            vignette.smoothness.Override(0.4f);

            EditorUtility.SetDirty(profile);
            return profile;
        }

        static T Override<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T component))
            {
                component = profile.Add<T>(true);
                component.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(component, profile);
            }
            component.active = true;
            return component;
        }
    }
}
