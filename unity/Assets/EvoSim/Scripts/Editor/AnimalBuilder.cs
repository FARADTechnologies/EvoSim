using System;
using System.IO;
using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace EvoSim.Unity.Editor
{
    /// <summary>
    /// Puts the animals into the scene: builds URP materials and a prefab with an Animator for
    /// each model in Art/Animals/animals.json (written by tools/animals/prepare_animals.py), or
    /// a plain stand-in shape for a species without a model, and adds the views, the camera
    /// controller and the on-screen panel.
    /// </summary>
    public static class AnimalBuilder
    {
        const string ArtFolder = "Assets/EvoSim/Art/Animals";
        const string PrefabFolder = "Assets/EvoSim/Prefabs/Animals";
        const string UiFolder = "Assets/EvoSim/UI";

        [Serializable]
        class MaterialInfo
        {
            public string name;
            public string folder;
            public string textures;
            public bool cutout;
            public float[] baseColor;
        }

        [Serializable]
        class ModelInfo
        {
            public string name;
            public string species;   // "Elk" or "Wolf"
            public string sex;       // "Male" or "Female"
            public string file;      // FBX path under Art/Animals
            public float scale;
            public float walkClipSpeed;
            public float runClipSpeed;
            public MaterialInfo[] materials;
        }

        [Serializable]
        class ModelList
        {
            public ModelInfo[] items;
        }

        [CliCommand("evosim_build_animals", "Build animal prefabs from Art/Animals/animals.json (stand-ins for species without a model) and add the animal views, camera controller and on-screen panel to the open scene (deferred task 'animals').", Tags = new[] { "evosim" })]
        static object BuildCommand()
        {
            return DeferredTask.Run("animals", Build);
        }

        public static object Build()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Ensure(PrefabFolder);
            var models = LoadModels();

            AnimalViews.SpeciesPrefabs Prefabs(string species, Color colour, Vector3 size)
            {
                var result = new AnimalViews.SpeciesPrefabs();
                foreach (var sex in new[] { "Male", "Female" })
                {
                    var info = models.FirstOrDefault(m => m.species == species && m.sex == sex);
                    var prefab = info != null ? FromModel(info) : StandIn($"{species}_{sex}_StandIn", colour, size);
                    if (sex == "Male") result.male = prefab;
                    else result.female = prefab;
                }
                return result;
            }

            var elk = Prefabs("Elk", new Color(0.45f, 0.3f, 0.18f), new Vector3(0.55f, 1.45f, 2f));
            var wolf = Prefabs("Wolf", new Color(0.4f, 0.4f, 0.42f), new Vector3(0.3f, 0.75f, 1.2f));

            var host = UnityEngine.Object.FindFirstObjectByType<SimulationHost>();
            var terrain = UnityEngine.Object.FindFirstObjectByType<Terrain>();
            if (host == null || terrain == null) throw new InvalidOperationException("The open scene needs a SimulationHost and a terrain.");

            var viewsGo = GameObject.Find("Animals");
            if (viewsGo == null) viewsGo = new GameObject("Animals");
            if (!viewsGo.TryGetComponent(out AnimalViews views)) views = viewsGo.AddComponent<AnimalViews>();
            views.Configure(host, terrain, elk, wolf);
            EditorUtility.SetDirty(views);

            var camera = Camera.main;
            if (!camera.TryGetComponent(out FlyCamera fly)) fly = camera.gameObject.AddComponent<FlyCamera>();
            fly.Configure(host, views, terrain);
            EditorUtility.SetDirty(fly);

            var hudGo = GameObject.Find("HUD");
            if (hudGo == null) hudGo = new GameObject("HUD");
            if (!hudGo.TryGetComponent(out UIDocument document)) document = hudGo.AddComponent<UIDocument>();
            document.panelSettings = PanelSettingsAsset();
            if (!hudGo.TryGetComponent(out SimulationHud hud)) hud = hudGo.AddComponent<SimulationHud>();
            hud.Configure(host, fly);
            EditorUtility.SetDirty(hud);
            EditorUtility.SetDirty(document);

            EditorSceneManager.MarkSceneDirty(viewsGo.scene);
            EditorSceneManager.SaveScene(viewsGo.scene);
            AssetDatabase.SaveAssets();
            return new
            {
                models = models.Select(m => $"{m.species} {m.sex}: {m.file}").ToArray(),
                standIns = new[] { elk.male, elk.female, wolf.male, wolf.female }.Where(p => p.name.Contains("StandIn")).Select(p => p.name).ToArray(),
            };
        }

        static ModelInfo[] LoadModels()
        {
            string path = $"{ArtFolder}/animals.json";
            if (!File.Exists(path)) return Array.Empty<ModelInfo>();
            return JsonUtility.FromJson<ModelList>("{\"items\":" + File.ReadAllText(path) + "}").items;
        }

        /// <summary>
        /// Imports an FBX as a generic rig, names its clips after the Animator states, and makes
        /// a prefab: a root holding the AnimalAnimator, which the views move and scale by body
        /// mass, and the model under it at the size set when it was prepared.
        /// </summary>
        static GameObject FromModel(ModelInfo info)
        {
            string fbx = $"{ArtFolder}/{info.file}";
            var materials = info.materials.ToDictionary(m => m.name, CreateMaterial);

            var importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
            if (importer == null) throw new FileNotFoundException("Model not imported yet", fbx);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;  // clips and bone optimisation need it
            importer.optimizeGameObjects = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Medium;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            foreach (var pair in materials)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
            var clips = importer.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = c.name.Substring(c.name.LastIndexOf('|') + 1);  // Blender writes "Armature|Walk"
                c.loopTime = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();

            string controllerPath = $"{PrefabFolder}/{info.name}.controller";
            // Reuse the asset on a rebuild: deleting it would leave prefabs pointing at nothing.
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var machine = controller.layers[0].stateMachine;
            foreach (var old in machine.states) machine.RemoveState(old.state);
            var modelClips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
            foreach (var clip in modelClips)
            {
                var state = machine.AddState(clip.name);
                state.motion = clip;
                if (clip.name == AnimalAnimator.Idle) machine.defaultState = state;
            }

            var root = new GameObject(info.name);
            try
            {
                var clipper = root.AddComponent<AnimalAnimator>();
                clipper.Configure(info.walkClipSpeed, info.runClipSpeed);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
                model.transform.SetParent(root.transform, false);
                model.transform.localScale *= info.scale;
                if (!model.TryGetComponent(out Animator animator)) animator = model.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().First();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    r.quality = SkinQuality.Bone2;
                    r.updateWhenOffscreen = false;
                }
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
                return PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/{info.name}.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static Material CreateMaterial(MaterialInfo info)
        {
            string dir = $"{ArtFolder}/{info.folder}";
            string albedo = $"{dir}/{info.textures}_albedo.png";
            string normal = $"{dir}/{info.textures}_normal.png";
            string mask = $"{dir}/{info.textures}_mask.png";
            bool hasAlbedo = File.Exists(albedo), hasNormal = File.Exists(normal), hasMask = File.Exists(mask);
            if (hasAlbedo)
            {
                var i = (TextureImporter)AssetImporter.GetAtPath(albedo);
                i.alphaIsTransparency = info.cutout;
                i.textureCompression = TextureImporterCompression.CompressedHQ;
                i.SaveAndReimport();
            }
            if (hasNormal)
            {
                var i = (TextureImporter)AssetImporter.GetAtPath(normal);
                i.textureType = TextureImporterType.NormalMap;
                i.SaveAndReimport();
            }
            if (hasMask)
            {
                var i = (TextureImporter)AssetImporter.GetAtPath(mask);
                i.sRGBTexture = false;
                i.SaveAndReimport();
            }

            string path = $"{dir}/{info.name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", hasAlbedo ? AssetDatabase.LoadAssetAtPath<Texture2D>(albedo) : null);
            mat.SetColor("_BaseColor", !hasAlbedo && info.baseColor != null && info.baseColor.Length >= 3
                ? new Color(info.baseColor[0], info.baseColor[1], info.baseColor[2]) : Color.white);
            mat.SetTexture("_BumpMap", hasNormal ? AssetDatabase.LoadAssetAtPath<Texture2D>(normal) : null);
            mat.SetKeyword(new LocalKeyword(mat.shader, "_NORMALMAP"), hasNormal);
            mat.SetTexture("_MetallicGlossMap", hasMask ? AssetDatabase.LoadAssetAtPath<Texture2D>(mask) : null);
            mat.SetKeyword(new LocalKeyword(mat.shader, "_METALLICSPECGLOSSMAP"), hasMask);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", hasMask ? 0.5f : 0.15f);  // fur and hide: dull
            mat.SetFloat("_AlphaClip", info.cutout ? 1f : 0f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.SetFloat("_Cull", info.cutout ? (float)CullMode.Off : (float)CullMode.Back);
            mat.SetKeyword(new LocalKeyword(mat.shader, "_ALPHATEST_ON"), info.cutout);
            mat.SetOverrideTag("RenderType", info.cutout ? "TransparentCutout" : "Opaque");
            mat.renderQueue = info.cutout ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>A plain body-sized block, so behaviour can be seen before a model exists.</summary>
        static GameObject StandIn(string name, Color colour, Vector3 size)
        {
            string matPath = $"{PrefabFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.SetColor("_BaseColor", colour);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);

            var root = new GameObject(name);
            try
            {
                root.AddComponent<AnimalAnimator>();
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
                body.transform.SetParent(root.transform, false);
                body.transform.localPosition = new Vector3(0f, size.y * 0.6f, 0f);
                body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                body.transform.localScale = new Vector3(size.x, size.z * 0.5f, size.y * 0.5f);
                body.GetComponent<MeshRenderer>().sharedMaterial = mat;
                return PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/{name}.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static PanelSettings PanelSettingsAsset()
        {
            Ensure(UiFolder);
            string themePath = $"{UiFolder}/EvoSimTheme.tss";
            if (!File.Exists(themePath))
            {
                File.WriteAllText(themePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(themePath, ImportAssetOptions.ForceSynchronousImport);
            }
            string path = $"{UiFolder}/EvoSimPanel.asset";
            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(settings, path);
            }
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath);
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1600, 900);
            EditorUtility.SetDirty(settings);
            return settings;
        }

        static void Ensure(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            Ensure(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
