using System;
using System.IO;
using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace EvoSim.Unity.Editor
{
    /// <summary>
    /// Puts the animals into the scene: builds a prefab with an Animator for each model in
    /// Art/Animals/animals.json (written by tools/animals/prepare_animals.py), or plain
    /// stand-in shapes for any species without a model, and adds the views, the camera
    /// controller and the on-screen panel.
    /// </summary>
    public static class AnimalBuilder
    {
        const string ArtFolder = "Assets/EvoSim/Art/Animals";
        const string PrefabFolder = "Assets/EvoSim/Prefabs/Animals";
        const string UiFolder = "Assets/EvoSim/UI";

        [Serializable]
        class ModelInfo
        {
            public string species;   // "Elk" or "Wolf"
            public string sex;       // "Male" or "Female"
            public string file;      // FBX path under Art/Animals
            public float referenceMassKg;
            public float scale;
            public float walkClipSpeed;
            public float runClipSpeed;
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

            AnimalViews.SpeciesPrefabs Prefabs(string species, float refMass, Color colour, Vector3 size)
            {
                var result = new AnimalViews.SpeciesPrefabs { referenceMassKg = refMass, prefabScale = 1f };
                foreach (var sex in new[] { "Male", "Female" })
                {
                    var info = models.FirstOrDefault(m => m.species == species && m.sex == sex);
                    var prefab = info != null ? FromModel(info) : StandIn($"{species}_{sex}_StandIn", colour, size);
                    if (sex == "Male") result.male = prefab;
                    else result.female = prefab;
                    if (info != null)
                    {
                        result.referenceMassKg = info.referenceMassKg;
                        result.prefabScale = info.scale;
                    }
                }
                return result;
            }

            var elk = Prefabs("Elk", 250f, new Color(0.45f, 0.3f, 0.18f), new Vector3(0.55f, 1.45f, 2f));
            var wolf = Prefabs("Wolf", 47f, new Color(0.4f, 0.4f, 0.42f), new Vector3(0.3f, 0.75f, 1.2f));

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
        /// Imports an FBX as a generic rig and makes a prefab with an Animator whose states
        /// are named after the model's clips (Idle, Walk, Run, Graze...).
        /// </summary>
        static GameObject FromModel(ModelInfo info)
        {
            string fbx = $"{ArtFolder}/{info.file}";
            var importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
            if (importer == null) throw new FileNotFoundException("Model not imported yet", fbx);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.optimizeGameObjects = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Medium;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.External;
            var clips = importer.defaultClipAnimations;
            foreach (var c in clips)
            {
                string n = c.name;
                c.loopTime = n != "Death" && n != "Attack";
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();

            string name = Path.GetFileNameWithoutExtension(info.file);
            string controllerPath = $"{PrefabFolder}/{name}.controller";
            AssetDatabase.DeleteAsset(controllerPath);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var machine = controller.layers[0].stateMachine;
            var modelClips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
            foreach (var clip in modelClips)
            {
                var state = machine.AddState(clip.name);
                state.motion = clip;
                if (clip.name == AnimalAnimator.Idle) machine.defaultState = state;
            }

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                if (!instance.TryGetComponent(out Animator animator)) animator = instance.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                if (!instance.TryGetComponent(out AnimalAnimator clipper)) clipper = instance.AddComponent<AnimalAnimator>();
                clipper.Configure(info.walkClipSpeed, info.runClipSpeed);
                foreach (var r in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    r.quality = SkinQuality.Bone2;
                    r.updateWhenOffscreen = false;
                }
                return PrefabUtility.SaveAsPrefabAsset(instance, $"{PrefabFolder}/{name}.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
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

            var root = new GameObject(name);
            try
            {
                root.AddComponent<Animator>();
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
