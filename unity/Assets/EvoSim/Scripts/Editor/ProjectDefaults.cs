using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EvoSim.Unity.Editor
{
    /// <summary>Project-wide player settings EvoSim relies on, applied in one place.</summary>
    public static class ProjectDefaults
    {
        [CliCommand("evosim_apply_project_defaults", "Apply EvoSim's project-wide settings: Direct3D 11 first on Windows, run in background, GPU Resident Drawer.", Tags = new[] { "evosim" })]
        static object Apply()
        {
            // Direct3D 12 hit an unrecoverable device error on the development laptop's
            // RTX 3050 during asset import; Direct3D 11 is the stable default, with 12 kept
            // as a fallback.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12 });

            // The simulation must keep running when the window loses focus.
            PlayerSettings.runInBackground = true;

            // Tens of thousands of trees are ordinary renderers; the GPU Resident Drawer
            // culls and instances them on the GPU (it needs Forward+, the SRP Batcher and the
            // BatchRendererGroup shader variants kept in builds).
            var urp = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.useSRPBatcher = true;
                urp.gpuResidentDrawerMode = GPUResidentDrawerMode.InstancedDrawing;
                urp.gpuResidentDrawerEnableOcclusionCullingInCameras = true;
                EditorUtility.SetDirty(urp);
            }
            var graphics = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            graphics.FindProperty("m_BrgStripping").intValue = 2; // Keep All
            graphics.ApplyModifiedProperties();

            AssetDatabase.SaveAssets();
            return new
            {
                windowsGraphicsApis = string.Join(",", PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64)),
                runInBackground = PlayerSettings.runInBackground,
                gpuResidentDrawer = urp != null ? urp.gpuResidentDrawerMode.ToString() : "no URP asset",
            };
        }
    }
}
